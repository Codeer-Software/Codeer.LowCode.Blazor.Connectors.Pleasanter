using Codeer.LowCode.Blazor.DataIO.Connectors;
using System.Globalization;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Server
{
    /// <summary>
    /// 本体が渡す問い合わせ (ConnectorSelectQuery / ConnectorAggregateQuery・条件の木) を、読み出し・集計の計画 (条件の構文木 <see cref="FilterNode"/>) にする。
    /// 結合先の列の条件と一覧をまたぐ条件 (exists) は「別の表を読んで集めた値との一致」に置き換える。扱えない形は拒否する (条件を落として続けない)。
    /// 条件を何に写すかは <see cref="PleasanterView"/>、実行は <see cref="QueryExecutor"/>。
    /// </summary>
    static class QueryPlanner
    {
        /// <summary>結合先を読むときに 1 回の要求に入れる値の数。</summary>
        internal const int JoinBatchSize = 50;

        /// <summary>主表の別名 (結合は結合の番号の文字)。</summary>
        internal const string MainAlias = "";

        internal static string Alias(int? joinId) => joinId is { } id ? id.ToString(CultureInfo.InvariantCulture) : MainAlias;

        internal static PleasanterException NotSupported(string what)
            => new($"{what} is not supported on a Pleasanter data source.", PleasanterErrorKind.NotSupported);

        /// <summary>行の集合 1 つ (主表と結合)。exists の中では Parent に外側がある。</summary>
        sealed class Scope
        {
            public PleasanterTableDefinition Definition { get; init; } = new();
            public List<JoinPlan> Joins { get; } = new();
            public Scope? Parent { get; init; }

            public JoinPlan Join(string alias)
                => Joins.FirstOrDefault(e => e.Alias == alias) ?? throw new PleasanterException($"The query refers to join '{alias}' that is not in its row source.");

            public PleasanterTableDefinition DefinitionOf(string alias) => alias == MainAlias ? Definition : Join(alias).Definition;
        }

        static async Task<Scope> CreateScopeAsync(ConnectorRowSource source, Scope? parent, Func<string, Task<PleasanterTableDefinition>> getDefinition)
        {
            var scope = new Scope { Definition = await getDefinition(source.TableName), Parent = parent };
            foreach (var join in source.Joins)
            {
                var sourceAlias = Alias(join.FromColumn.JoinId);
                var definition = await getDefinition(join.TableName);
                CheckColumn(scope.DefinitionOf(sourceAlias), join.FromColumn.Name);
                CheckColumn(definition, join.ToColumnName);
                scope.Joins.Add(new JoinPlan
                {
                    Alias = Alias(join.JoinId),
                    SourceAlias = sourceAlias,
                    SourceColumn = join.FromColumn.Name,
                    DestinationColumn = join.ToColumnName,
                    CompareAsText = join.CompareAsText,
                    Definition = definition,
                });
            }
            return scope;
        }

        //コメントと添付の列は読み書きだけ (条件・並び・集計には使えない。値が JSON)
        static void RejectComments(string column)
        {
            if (column == PleasanterTableDefinition.CommentsColumn)
                throw new PleasanterException("The Comments column of Pleasanter can only be read and written. It cannot be used in conditions, sorting or aggregation.", PleasanterErrorKind.NotSupported);
            if (PleasanterTableDefinition.IsAttachmentsColumn(column))
                throw new PleasanterException($"The attachments column '{column}' of Pleasanter can only be read and written. It cannot be used in conditions, sorting or aggregation.", PleasanterErrorKind.NotSupported);
        }

        static void CheckColumn(PleasanterTableDefinition definition, string column)
        {
            if (definition.FindColumn(column) == null)
                throw new PleasanterException($"Table '{definition.Name}' has no column '{column}' (it is not a standard column and does not appear in the editor, grid or column settings of the Pleasanter site).");
        }

        //列の参照 (この行の集合の表の列)。別名と列名
        static (string Alias, string Column) Column(Scope scope, ConnectorColumnRef column)
        {
            var alias = Alias(column.JoinId);
            CheckColumn(scope.DefinitionOf(alias), column.Name);
            return (alias, column.Name);
        }

        // ---------------------------------------------------------------- 読み出し

        /// <summary>本体の読み出しの問い合わせを計画にする。並びには結合先の列を含められる (メモリで並べる)。</summary>
        internal static async Task<ReadPlan> SelectAsync(ConnectorSelectQuery query, Func<string, Task<PleasanterTableDefinition>> getDefinition)
        {
            var scope = await CreateScopeAsync(query.Source, null, getDefinition);
            var plan = new ReadPlan
            {
                Definition = scope.Definition,
                Joins = scope.Joins,
                Limit = query.Limit,
                Offset = query.Offset,
                IncludeTotalCount = query.IncludeTotalCount,
            };
            foreach (var column in query.Columns)
            {
                var (alias, name) = Column(scope, column);
                plan.Columns.Add(new ResultColumn { Alias = alias, Column = name });
            }
            foreach (var order in query.OrderBy)
            {
                var (alias, name) = Column(scope, order.Column);
                RejectComments(name);
                plan.Order.Add(new OrderItem(alias, name, order.IsDescending));
            }
            (plan.Where, plan.IsEmpty) = await WhereAsync(query.Source.Where, scope, getDefinition);
            return plan;
        }

        /// <summary>表 1 つの条件 (書き込みの前の確かめ)。結合・exists は来ない。</summary>
        internal static async Task<FilterNode> FilterAsync(PleasanterTableDefinition definition, ConnectorCondition condition, Func<string, Task<PleasanterTableDefinition>> getDefinition)
            => await new ConditionConverter(getDefinition).ConvertAsync(condition, new Scope { Definition = definition });

        //条件 (畳んだもの) と、必ず偽か
        static async Task<(FilterNode? Where, bool IsEmpty)> WhereAsync(ConnectorCondition? where, Scope scope, Func<string, Task<PleasanterTableDefinition>> getDefinition)
        {
            if (where == null) return (null, false);
            var node = Fold(await new ConditionConverter(getDefinition).ConvertAsync(where, scope));
            if (node is ConstNode constant) return (null, !constant.Value);
            return (node, false);
        }

        // ---------------------------------------------------------------- 条件

        /// <summary>
        /// 結合先の列の比較を、主表の条件 (真になる行・偽になる行) に持ち上げる。
        /// 結合ごとに「結合先の表を条件で読んで結合先の列の値を集め、結合元の列がそのどれかに一致」に置き換える (多段は主表までくり返す)。
        /// missing は結合先の行が無いとき (結合元が null・相手が無い) の比較の値: true (空である) / false (空でない) / null (不明)。
        /// </summary>
        static FilterNode LiftJoined(Scope scope, string alias, FilterNode trueFilter, FilterNode falseFilter, bool? missing)
        {
            while (alias != MainAlias)
            {
                var join = scope.Join(alias);
                var trueKeys = new InSetNode(join.SourceColumn, new KeySource { Definition = join.Definition, Filter = trueFilter, Column = join.DestinationColumn, CompareAsText = join.CompareAsText });
                var falseKeys = new InSetNode(join.SourceColumn, new KeySource { Definition = join.Definition, Filter = falseFilter, Column = join.DestinationColumn, CompareAsText = join.CompareAsText });
                //結合先の行が無い行は missing の値になる (not (一致) は結合元が空の行も真。InSetNode)
                trueFilter = missing == true ? new NotNode(falseKeys) : trueKeys;
                falseFilter = missing == false ? new NotNode(trueKeys) : falseKeys;
                alias = join.SourceAlias;
            }
            return new TriNode(trueFilter, falseFilter);
        }

        sealed class ConditionConverter
        {
            readonly Func<string, Task<PleasanterTableDefinition>> _getDefinition;

            public ConditionConverter(Func<string, Task<PleasanterTableDefinition>> getDefinition) => _getDefinition = getDefinition;

            public async Task<FilterNode> ConvertAsync(ConnectorCondition condition, Scope scope)
            {
                switch (condition)
                {
                    case ConnectorNoRowsCondition:
                        return new ConstNode(false);
                    case ConnectorAndCondition and:
                        {
                            var children = new List<FilterNode>();
                            foreach (var child in and.Conditions) children.Add(await ConvertAsync(child, scope));
                            return new AndNode(children);
                        }
                    case ConnectorOrCondition or:
                        {
                            var children = new List<FilterNode>();
                            foreach (var child in or.Conditions) children.Add(await ConvertAsync(child, scope));
                            return new OrNode(children);
                        }
                    case ConnectorIsNullCondition isNull:
                        {
                            var (alias, column) = ConditionColumn(scope, isNull.Column);
                            var empty = new PredicateNode(column, PredicateOperator.IsNull, null);
                            var notEmpty = new PredicateNode(column, PredicateOperator.IsNotNull, null);
                            if (alias == MainAlias) return isNull.IsNot ? notEmpty : empty;
                            //結合先の行が無ければ結合先の列は空
                            return isNull.IsNot ? LiftJoined(scope, alias, notEmpty, empty, false) : LiftJoined(scope, alias, empty, notEmpty, true);
                        }
                    case ConnectorCompareCondition compare:
                        {
                            var (alias, column) = ConditionColumn(scope, compare.Column);
                            return Leaf(scope, alias, column, new PredicateNode(column, ToOperator(compare.Comparison), compare.Value));
                        }
                    case ConnectorContainsCondition contains:
                        {
                            var (alias, column) = ConditionColumn(scope, contains.Column);
                            var node = Leaf(scope, alias, column, new PredicateNode(column, PredicateOperator.Like, contains.Text));
                            return contains.IsNot ? new NotNode(node) : node;
                        }
                    case ConnectorInCondition inCondition:
                        {
                            var (alias, column) = ConditionColumn(scope, inCondition.Column);
                            var values = inCondition.Values.Select(e => Leaf(scope, alias, column, new PredicateNode(column, PredicateOperator.Equal, e))).ToList();
                            FilterNode node = values.Count == 1 ? values[0] : new OrNode(values);
                            return inCondition.IsNot ? new NotNode(node) : node;
                        }
                    case ConnectorExistsCondition exists:
                        return await ExistsAsync(exists, scope);
                    case ConnectorOuterColumnCondition outer:
                        return Correlation(outer, scope);
                    default:
                        throw NotSupported($"The condition '{condition.GetType().Name}'");
                }
            }

            static (string Alias, string Column) ConditionColumn(Scope scope, ConnectorColumnRef column)
            {
                var (alias, name) = Column(scope, column);
                RejectComments(name);
                return (alias, name);
            }

            //列の比較 1 つ。結合先の列なら持ち上げる (列の値が空の行は、比較にもその否定にも合わない)
            static FilterNode Leaf(Scope scope, string alias, string column, PredicateNode term)
            {
                if (alias == MainAlias) return term;
                var notEmpty = new PredicateNode(column, PredicateOperator.IsNotNull, null);
                return LiftJoined(scope, alias, And(notEmpty, term), And(notEmpty, new NotNode(term)), null);
            }

            static FilterNode And(FilterNode a, FilterNode b) => new AndNode(new List<FilterNode> { a, b });

            static PredicateOperator ToOperator(ConnectorComparison comparison) => comparison switch
            {
                ConnectorComparison.Equal => PredicateOperator.Equal,
                ConnectorComparison.NotEqual => PredicateOperator.NotEqual,
                ConnectorComparison.LessThan => PredicateOperator.LessThan,
                ConnectorComparison.LessThanOrEqual => PredicateOperator.LessThanOrEqual,
                ConnectorComparison.GreaterThan => PredicateOperator.GreaterThan,
                ConnectorComparison.GreaterThanOrEqual => PredicateOperator.GreaterThanOrEqual,
                _ => throw NotSupported($"The comparison '{comparison}'"),
            };

            //子の主表の列 = 外側の主表の列 だけを結び付きとして受け付ける
            static FilterNode Correlation(ConnectorOuterColumnCondition outer, Scope scope)
            {
                if (scope.Parent == null) throw NotSupported("A condition that refers to an outer table outside of a condition across a list");
                if (outer.Comparison != ConnectorComparison.Equal)
                    throw NotSupported("A condition across a list other than 'child column = parent column'");
                if (outer.Column.JoinId != null || outer.OuterColumn.JoinId != null)
                    throw NotSupported("A condition across a list that is linked through a joined table");
                CheckColumn(scope.Definition, outer.Column.Name);
                CheckColumn(scope.Parent.Definition, outer.OuterColumn.Name);
                RejectComments(outer.Column.Name);
                RejectComments(outer.OuterColumn.Name);
                return new CorrelationNode(outer.Column.Name, outer.OuterColumn.Name);
            }

            //一覧をまたぐ条件 (子の表に合う行がある) → 子の表を条件で読んで子の列の値を集め、親の列がそのどれかに一致
            async Task<FilterNode> ExistsAsync(ConnectorExistsCondition exists, Scope scope)
            {
                if (exists.Source.Where == null) throw NotSupported("A condition across a list without a link to the parent");
                var child = await CreateScopeAsync(exists.Source, scope, _getDefinition);
                var tree = await ConvertAsync(exists.Source.Where, child);
                CorrelationNode? correlation = null;
                tree = ExtractCorrelation(tree, ref correlation);
                if (correlation == null) throw NotSupported("A condition across a list without a link to the parent");

                var keys = new InSetNode(correlation.OuterColumn, new KeySource { Definition = child.Definition, Filter = tree, Column = correlation.InnerColumn });
                //exists は真か偽 (不明にならない)。親の列が空なら偽 (否定は真。InSetNode の not)
                FilterNode node = new TriNode(keys, new NotNode(keys));
                return exists.IsNot ? new NotNode(node) : node;
            }

            //結び付きは and でつながる位置に 1 つだけ (or の中は拒否)。取り除いて「真」にする
            static FilterNode ExtractCorrelation(FilterNode node, ref CorrelationNode? found)
            {
                switch (node)
                {
                    case CorrelationNode correlation:
                        if (found != null) throw NotSupported("A condition across a list with more than one link column");
                        found = correlation;
                        return new ConstNode(true);
                    case AndNode and:
                        {
                            var children = new List<FilterNode>();
                            foreach (var child in and.Children) children.Add(ExtractCorrelation(child, ref found));
                            return new AndNode(children);
                        }
                    default:
                        if (HasCorrelation(node)) throw NotSupported("A condition across a list whose link is inside or");
                        return node;
                }
            }

            static bool HasCorrelation(FilterNode node) => node switch
            {
                CorrelationNode => true,
                TriNode tri => HasCorrelation(tri.True) || HasCorrelation(tri.False),
                InSetNode inSet => HasCorrelation(inSet.Source.Filter),
                NotNode not => HasCorrelation(not.Child),
                AndNode and => and.Children.Any(HasCorrelation),
                OrNode or => or.Children.Any(HasCorrelation),
                _ => false,
            };
        }

        /// <summary>
        /// 定数を畳む (and / or / not の中の真・偽を消す)。positive = 式が真になる条件、false = 式が偽になる条件。
        /// 真の条件と偽の条件を別に持つ比較 (TriNode) は向きに合う方を使う。それを含まない部分は not をそのまま残す。
        /// </summary>
        internal static FilterNode Fold(FilterNode node, bool positive = true)
        {
            if (!positive && !HasTri(node))
            {
                var folded = Fold(node, true);
                return folded is ConstNode c ? new ConstNode(!c.Value) : new NotNode(folded);
            }
            switch (node)
            {
                case TriNode tri:
                    return Fold(positive ? tri.True : tri.False, true);
                case NotNode not:
                    return Fold(not.Child, !positive);
                case AndNode and:
                    //偽になる条件は「どれかが偽」
                    return positive ? FoldAnd(and.Children.Select(e => Fold(e, true))) : FoldOr(and.Children.Select(e => Fold(e, false)));
                case OrNode or:
                    return positive ? FoldOr(or.Children.Select(e => Fold(e, true))) : FoldAnd(or.Children.Select(e => Fold(e, false)));
                default:
                    return node;
            }
        }

        static bool HasTri(FilterNode node) => node switch
        {
            TriNode => true,
            NotNode not => HasTri(not.Child),
            AndNode and => and.Children.Any(HasTri),
            OrNode or => or.Children.Any(HasTri),
            _ => false,
        };

        static FilterNode FoldAnd(IEnumerable<FilterNode> folded)
        {
            var children = new List<FilterNode>();
            foreach (var child in folded)
            {
                if (child is ConstNode c)
                {
                    if (!c.Value) return new ConstNode(false);
                    continue;
                }
                children.Add(child);
            }
            return children.Count == 0 ? new ConstNode(true) : children.Count == 1 ? children[0] : new AndNode(children);
        }

        static FilterNode FoldOr(IEnumerable<FilterNode> folded)
        {
            var children = new List<FilterNode>();
            foreach (var child in folded)
            {
                if (child is ConstNode c)
                {
                    if (c.Value) return new ConstNode(true);
                    continue;
                }
                children.Add(child);
            }
            return children.Count == 0 ? new ConstNode(false) : children.Count == 1 ? children[0] : new OrNode(children);
        }

        // ---------------------------------------------------------------- 集計

        /// <summary>
        /// 本体の集計の問い合わせを計画にする。軸・集計する値・絞り込み・並び・上限・行を選ぶ集計 (WithinGroupsOf) を受け付ける。
        /// </summary>
        internal static async Task<AggregatePlan> AggregateAsync(ConnectorAggregateQuery query, Func<string, Task<PleasanterTableDefinition>> getDefinition)
        {
            var scope = await CreateScopeAsync(query.Source, null, getDefinition);
            var plan = new AggregatePlan
            {
                Definition = scope.Definition,
                Joins = scope.Joins,
                Having = query.Having,
                OrderBy = query.OrderBy,
                Limit = query.Limit,
            };
            foreach (var group in query.Groups)
            {
                var bucket = group.Bucket is { } unit ? new DateBucketSpec(unit, group.UtcOffsetMinutes, group.FiscalYearStartMonth - 1) : null;
                plan.Groups.Add(new AggregateGroupPlan(AggregateColumn(scope, group.Column, bucket), group.DisplayColumn == null ? null : AggregateColumn(scope, group.DisplayColumn, null)));
            }
            foreach (var measure in query.Measures)
                plan.Measures.Add(new AggregateMeasurePlan(measure.Function, measure.Column == null ? null : AggregateColumn(scope, measure.Column, null)));
            foreach (var having in query.Having)
            {
                if (having.MeasureIndex < 0 || plan.Measures.Count <= having.MeasureIndex) throw new PleasanterException("The aggregation filters by a measure that is not in the query.");
            }
            (plan.Where, plan.IsEmpty) = await WhereAsync(query.Source.Where, scope, getDefinition);

            if (query.WithinGroupsOf is { } within)
            {
                //選ぶ集計の軸の列は、この集計の行で求める (同じ表・同じ番号の結合が入っている約束)
                if (within.WithinGroupsOf != null || within.Source.TableName != query.Source.TableName) throw NotSupported("This form of an aggregation within the groups of another aggregation");
                plan.Within = await AggregateAsync(within, getDefinition);
                foreach (var group in plan.Within.Groups) scope.DefinitionOf(group.Column.Alias);
            }
            return plan;
        }

        static AggregateColumn AggregateColumn(Scope scope, ConnectorColumnRef column, DateBucketSpec? bucket)
        {
            var (alias, name) = Column(scope, column);
            RejectComments(name);
            return new AggregateColumn(alias, name, bucket);
        }
    }
}

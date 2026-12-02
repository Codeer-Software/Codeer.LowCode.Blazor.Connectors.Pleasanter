using Codeer.LowCode.Blazor.DataIO.Connectors;
using Codeer.LowCode.Blazor.Repository.Match;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Server
{
    /// <summary>読み出しの結果の 1 列。</summary>
    class ResultColumn
    {
        /// <summary>表の別名 (主表は <see cref="QueryPlanner.MainAlias"/>・結合は結合の番号の文字)。</summary>
        public string Alias { get; init; } = string.Empty;
        public string Column { get; init; } = string.Empty;
    }

    /// <summary>結合 1 つ (本体の ConnectorJoin)。プリザンターでは結合せず、主表を読んだあと値を集めて読み、メモリで突き合わせる。</summary>
    class JoinPlan
    {
        public string Alias { get; init; } = string.Empty;
        public string SourceAlias { get; init; } = string.Empty;
        public string SourceColumn { get; init; } = string.Empty;
        public string DestinationColumn { get; init; } = string.Empty;
        /// <summary>両辺を文字にして比べる結合 (数の 1 と文字の "01" は結ばない)。</summary>
        public bool CompareAsText { get; init; }
        public PleasanterTableDefinition Definition { get; init; } = new();
    }

    /// <summary>並びの 1 項目。</summary>
    record OrderItem(string Alias, string Column, bool Descending);

    /// <summary>読み出しの計画。</summary>
    class ReadPlan
    {
        public string MainAlias => QueryPlanner.MainAlias;
        public PleasanterTableDefinition Definition { get; init; } = new();
        public List<ResultColumn> Columns { get; } = new();
        public List<JoinPlan> Joins { get; init; } = new();
        /// <summary>条件 (畳んだ構文木)。条件なしは null。結合先の列・一覧をまたぐ条件は、別の表を読んで集めた値との一致 (<see cref="InSetNode"/>) になっている。</summary>
        public FilterNode? Where { get; set; }
        /// <summary>条件が必ず偽。要求を送らずに 0 行を返す。</summary>
        public bool IsEmpty { get; set; }
        /// <summary>並び (結合先の列を含む)。</summary>
        public List<OrderItem> Order { get; } = new();
        /// <summary>読む行数。null なら全部。</summary>
        public int? Limit { get; set; }
        public int Offset { get; set; }
        /// <summary>条件に合う行の数も返す。</summary>
        public bool IncludeTotalCount { get; set; }
    }

    // ---------------------------------------------------------------- 条件の構文木

    /// <summary>条件の構文木。</summary>
    abstract record FilterNode;
    record ConstNode(bool Value) : FilterNode;
    record AndNode(List<FilterNode> Children) : FilterNode;
    record OrNode(List<FilterNode> Children) : FilterNode;
    record NotNode(FilterNode Child) : FilterNode;

    enum PredicateOperator
    {
        Equal,
        NotEqual,
        LessThan,
        LessThanOrEqual,
        GreaterThan,
        GreaterThanOrEqual,
        /// <summary>部分一致。値は含む文字。</summary>
        Like,
        IsNull,
        IsNotNull,
    }

    /// <summary>主表 (この条件で絞る表) の列の比較 1 つ。値は本体が渡した値 (null でない)。</summary>
    record PredicateNode(string Column, PredicateOperator Operator, object? Value) : FilterNode;

    /// <summary>
    /// 真になる行の条件と偽になる行の条件を別に持つ比較 (結合先の列の比較・一覧をまたぐ条件)。どちらにも入らない行は「不明」(列の値が空の行の比較)。
    /// not の中では False を使う (空の値の行が、否定つきの条件にも合わないようにする)。
    /// </summary>
    record TriNode(FilterNode True, FilterNode False) : FilterNode;
    /// <summary>
    /// 列の値が、別の表を読んで集める値 (<see cref="KeySource"/>) のどれかに一致する。真か偽 (不明にならない): 列が null の行は偽、
    /// その not は列が null の行も真 (結合先・子の行が無い行を拾うのに使う)。
    /// </summary>
    record InSetNode(string Column, KeySource Source) : FilterNode;
    /// <summary>列の値が Values のどれかに一致する (<see cref="InSetNode"/> の値を集めたあと。値は列の種類の .NET の値)。列が null の行は偽、not は列が null の行も真。</summary>
    sealed record ValuesNode(string Column, List<object> Values) : FilterNode
    {
        readonly HashSet<string> _keys = Values.Select(PleasanterValues.KeyText).ToHashSet(StringComparer.Ordinal);

        /// <summary>行の値が一致するか (値の文字 = <see cref="PleasanterValues.KeyText"/> で比べる)。</summary>
        public bool Contains(object? value) => value != null && _keys.Contains(PleasanterValues.KeyText(value));
    }
    /// <summary>一覧をまたぐ条件の結び付き (子の列 = 親の列)。exists の中でだけ現れ、読み替えで取り除く。</summary>
    record CorrelationNode(string InnerColumn, string OuterColumn) : FilterNode;

    /// <summary>別の表を条件で読んで、1 つの列の値を集める (結合先の列の条件・一覧をまたぐ条件)。</summary>
    sealed class KeySource
    {
        public PleasanterTableDefinition Definition { get; init; } = new();
        /// <summary>その表の条件 (畳む前)。</summary>
        public FilterNode Filter { get; init; } = new ConstNode(true);
        /// <summary>集める列。</summary>
        public string Column { get; init; } = string.Empty;
        /// <summary>集めた値を、文字にして比べる結合の相手の列の値にする (<see cref="JoinPlan.CompareAsText"/>)。</summary>
        public bool CompareAsText { get; init; }
    }

    // ---------------------------------------------------------------- 集計

    /// <summary>列 (表の別名と列)。Bucket があれば、日付・日時の列を期間の開始に丸めた値 (本体の日付の軸)。</summary>
    record AggregateColumn(string Alias, string Column, DateBucketSpec? Bucket = null);
    /// <summary>
    /// 日付の丸め。ShiftMinutes は丸める前に足す分 (時差)、FiscalMonths は四半期・年を切る前に引いて丸めた後に足す月数 (年度の始まりの月 - 1)。
    /// </summary>
    record DateBucketSpec(DateBucket Unit, int ShiftMinutes, int FiscalMonths);

    /// <summary>集計の軸。Display は表示名の列 (無ければ null)。</summary>
    record AggregateGroupPlan(AggregateColumn Column, AggregateColumn? Display);

    /// <summary>集計する値。Column が null なら行の数。</summary>
    record AggregateMeasurePlan(AggregateFunction Function, AggregateColumn? Column);

    /// <summary>集計の計画 (本体の ConnectorAggregateQuery)。プリザンターの API に集計は無いので、行を読んでメモリで集計する。</summary>
    class AggregatePlan
    {
        public string MainAlias => QueryPlanner.MainAlias;
        public PleasanterTableDefinition Definition { get; init; } = new();
        public List<JoinPlan> Joins { get; init; } = new();
        /// <summary>条件 (畳んだもの)。条件なしは null。</summary>
        public FilterNode? Where { get; set; }
        /// <summary>条件が必ず偽。要求を送らない。</summary>
        public bool IsEmpty { get; set; }
        public List<AggregateGroupPlan> Groups { get; } = new();
        public List<AggregateMeasurePlan> Measures { get; } = new();
        /// <summary>集計した値での絞り込み (本体の部品のまま。値は Measures の位置で指す)。</summary>
        public List<ConnectorAggregateHaving> Having { get; init; } = new();
        /// <summary>並び (本体の部品のまま。先頭から順に比べる)。</summary>
        public List<ConnectorAggregateOrder> OrderBy { get; init; } = new();
        public int? Limit { get; set; }
        /// <summary>行を選ぶ集計 (本体の WithinGroupsOf)。この集計の行のうち、選ぶ集計が返した軸の値の組と一致する行だけを集計する。無ければ null。</summary>
        public AggregatePlan? Within { get; set; }
    }
}

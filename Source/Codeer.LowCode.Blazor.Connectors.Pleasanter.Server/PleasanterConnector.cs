using Codeer.LowCode.Blazor.DataIO.Connectors;
using Codeer.LowCode.Blazor.DataIO.Db.Definition;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Server
{
    /// <summary>
    /// プリザンターのデータソース 1 つを受け持つコネクター。本体が渡す問い合わせを、プリザンターの API (一覧の View・作成・更新・削除) にする。
    /// View に正確に写せない条件・並び・結合・集計は、行を読んでメモリで処理する。
    /// ホストは DbAccessor (Codeer.LowCode.Blazor.DbAccess) の Connectors に渡す: <c>new DbAccessor(dataSources) { Connectors = connections.Select(e => new PleasanterConnector(e, metadataFile)).ToArray() }</c>。
    /// プリザンターへの書き込みはトランザクションに入らない (1 件ごとに確定し、ロールバックで戻らない)。
    /// 名前で呼ぶ処理 (ExecuteSqlField のストアドプロシージャ) は、プリザンターの拡張 SQL として実行する (<see cref="CallProcedureAsync"/>)。
    /// </summary>
    public class PleasanterConnector : IDataSourceProcedureConnector
    {
        readonly PleasanterConnection _connection;
        readonly PleasanterMetadataFile? _metadataFile;

        /// <param name="connection">プリザンターへの接続 (<see cref="PleasanterConnection.FromDataSources"/>)。</param>
        /// <param name="metadataFile">
        /// 表の定義の出所。指定すると表の定義をこのファイルから読み、プリザンターに取りに行かない (ファイルに無い表は無い)。
        /// デザイナは <see cref="PleasanterMetadataFile.FromProject"/>、Web アプリは <see cref="PleasanterMetadataFile.FromDeployedDesign"/>。
        /// null なら表ごとに最初の 1 回プリザンターのサイトの設定 (getsite) を読む。
        /// </param>
        public PleasanterConnector(PleasanterConnection connection, PleasanterMetadataFile? metadataFile = null)
        {
            _connection = connection;
            _metadataFile = metadataFile;
        }

        internal PleasanterConnection Connection => _connection;

        public string DataSourceName => _connection.Settings.Name;

        // ---------------------------------------------------------------- 定義

        //表の定義。ファイルから読むときは、サイト ID を接続文字列の Sites のものにする (ファイルのサイト ID は書き出した環境のもの)
        internal Task<PleasanterTableDefinition> GetDefinitionAsync(string table)
        {
            if (_metadataFile == null) return _connection.GetTableDefinitionAsync(table);
            if (!_connection.Settings.Sites.TryGetValue(table, out var siteId))
                throw new PleasanterException($"Pleasanter data source '{DataSourceName}': table '{table}' is not in Sites of the connection string.", PleasanterErrorKind.NotFound);
            var definition = _metadataFile.Load(DataSourceName).FirstOrDefault(e => e.Name == table) ?? throw _metadataFile.TableNotFound(DataSourceName, table);
            return Task.FromResult(definition.WithSiteId(siteId));
        }

        public async Task<List<DbTableDefinition>> GetTableDefinitionsAsync()
        {
            //ファイルから読むときは、ファイルにあって接続文字列の Sites にもある表
            if (_metadataFile != null)
                return _metadataFile.Load(DataSourceName).Where(e => _connection.Settings.Sites.ContainsKey(e.Name)).Select(e => e.ToTableDefinition()).ToList();
            return (await _connection.GetTableDefinitionsAsync()).Select(e => e.ToTableDefinition()).ToList();
        }

        //表が無いときは、どこを直せばよいか (接続文字列の Sites・メタ情報の更新) を入れた例外で伝える
        public async Task<DbTableDefinition?> GetTableDefinitionAsync(string tableName)
            => (await GetDefinitionAsync(tableName)).ToTableDefinition();

        // ---------------------------------------------------------------- 読み出し

        public async Task<ConnectorSelectResult> SelectAsync(ConnectorSelectQuery query)
        {
            var (rows, totalCount) = await QueryExecutor.ReadAsync(_connection, await QueryPlanner.SelectAsync(query, GetDefinitionAsync));
            return new ConnectorSelectResult { Rows = rows, TotalCount = totalCount };
        }

        public async Task<ConnectorAggregateResult> AggregateAsync(ConnectorAggregateQuery query)
            => await QueryExecutor.AggregateAsync(_connection, await QueryPlanner.AggregateAsync(query, GetDefinitionAsync));

        // ---------------------------------------------------------------- 書き込み

        public async Task<ConnectorInsertResult> InsertAsync(ConnectorInsertCommand command)
        {
            var definition = await GetDefinitionAsync(command.TableName);
            if (command.KeyColumnNames.Any(e => e != definition.KeyColumn) || 1 < command.KeyColumnNames.Count) throw IdNotKey(definition);
            var body = CreateBody(_connection, definition, command.Values, true, out var attachments);
            //作成では消す添付は無い (足すものだけ送る)
            foreach (var change in attachments.Values) change.Deletions.Clear();
            AddAttachments(body, attachments);
            var id = await _connection.CreateAsync(definition, body);
            //読み出しで返すキーの列の値と同じ型 (decimal)
            return new ConnectorInsertResult { KeyValues = command.KeyColumnNames.Select(_ => (object)(decimal)id).ToArray() };
        }

        public async Task<ConnectorUpdateResult> UpdateAsync(ConnectorUpdateCommand command)
        {
            var definition = await GetDefinitionAsync(command.TableName);
            var id = GetId(definition, command.Key);
            var body = CreateBody(_connection, definition, command.Values, false, out var attachments);
            var target = await TargetAsync(definition, id, command.ExpectedVersion, command.Where);
            if (attachments.Any(e => e.Value.Deletions.Count != 0))
            {
                //消す添付は、このレコードのその列に今あるものだけ送る (プリザンターは別のレコードの添付の Guid でも消してしまう)
                var row = (await QueryExecutor.ReadRowsAsync(_connection, definition, target)).FirstOrDefault();
                if (row == null) return new ConnectorUpdateResult { IsUpdated = false };
                foreach (var (column, change) in attachments)
                {
                    if (change.Deletions.Count == 0) continue;
                    var guids = PleasanterAttachments.ReadGuids(row.GetValueOrDefault(column) as string);
                    change.Deletions.RemoveAll(e => !guids.Contains(e, StringComparer.OrdinalIgnoreCase));
                }
            }
            else if (await QueryExecutor.CountAsync(_connection, definition, target) == 0) return new ConnectorUpdateResult { IsUpdated = false };
            AddAttachments(body, attachments);
            if (body.Count != 0) await _connection.UpdateAsync(id, body);
            return new ConnectorUpdateResult { IsUpdated = true };
        }

        public async Task<ConnectorDeleteResult> DeleteAsync(ConnectorDeleteCommand command)
        {
            var definition = await GetDefinitionAsync(command.TableName);
            var id = GetId(definition, command.Key);
            if (await QueryExecutor.CountAsync(_connection, definition, await TargetAsync(definition, id, null, null)) == 0) return new ConnectorDeleteResult();
            await _connection.DeleteAsync(id);
            return new ConnectorDeleteResult();
        }

        static PleasanterException IdNotKey(PleasanterTableDefinition definition)
            => new($"A record of Pleasanter table '{definition.Name}' can only be written by its id. Bind the Id field to the column '{definition.KeyColumn}'.");

        static long GetId(PleasanterTableDefinition definition, List<ConnectorColumnValue> key)
        {
            if (key.Count != 1 || key[0].ColumnName != definition.KeyColumn) throw IdNotKey(definition);
            var value = key[0].Value;
            if (value != null && PleasanterValues.TryConvert(PleasanterColumnKind.Number, value, out var converted) &&
                converted is decimal d && d == decimal.Truncate(d) && 0 < d && d <= long.MaxValue)
                return (long)d;
            throw new PleasanterException($"The id of the Pleasanter record to write is missing or invalid (table '{definition.Name}').", PleasanterErrorKind.InvalidRequest);
        }

        //書き込みの対象の行の条件: サイトの中で ID が一致し、版 (楽観ロック)・ほかの条件 (削除済みでないことなど) にも合う行。
        //レコードの URL (api/items/{id}/update) は別のサイトの行でも通るので、書く前にいつもサイトの URL とこの条件で確かめる。
        //確かめてから書くまでの間に別の更新が入ることは防げない
        async Task<FilterNode> TargetAsync(PleasanterTableDefinition definition, long id, ConnectorColumnValue? expectedVersion, ConnectorCondition? where)
        {
            var conditions = new List<FilterNode> { new PredicateNode(definition.KeyColumn, PredicateOperator.Equal, (decimal)id) };
            if (expectedVersion != null)
            {
                if (definition.FindColumn(expectedVersion.ColumnName) == null) throw new PleasanterException($"Table '{definition.Name}' has no column '{expectedVersion.ColumnName}'.");
                conditions.Add(expectedVersion.Value == null
                    ? new PredicateNode(expectedVersion.ColumnName, PredicateOperator.IsNull, null)
                    : new PredicateNode(expectedVersion.ColumnName, PredicateOperator.Equal, expectedVersion.Value));
            }
            if (where != null) conditions.Add(await QueryPlanner.FilterAsync(definition, where, GetDefinitionAsync));
            return conditions.Count == 1 ? conditions[0] : new AndNode(conditions);
        }

        //添付の変更を本文の AttachmentsHash に入れる (足すものも消すものも無い列は送らない)
        static void AddAttachments(JsonObject body, Dictionary<string, PleasanterAttachments.Change> attachments)
        {
            foreach (var (column, change) in attachments)
            {
                if (change.IsEmpty) continue;
                if (body["AttachmentsHash"] is not JsonObject hash)
                {
                    hash = new JsonObject();
                    body["AttachmentsHash"] = hash;
                }
                hash[column] = PleasanterAttachments.ToRequest(change.Additions, change.Deletions);
            }
        }

        /// <summary>
        /// 要求の本文 (標準の列はそのまま、拡張の列は ClassHash などの中)。読み取り専用の列は、作成ではキー以外は値があっても送らず、キーに値があればエラー。更新の対象に入っていればエラー。
        /// 作成では値が null の列は送らない (プリザンターの既定値になる)。
        /// 更新で値が null の列は、プリザンターが空として受け付ける値を送る (null を送ると無視される・400 になる列があるため):
        /// 文字 → ""・数値 → null (null を持てない数値の列は 0 になる)・日付 → 空の日付 (EmptyDate)・チェック → false・Status / Manager / Owner など null を持てない標準の数値 → 0。
        /// 添付の列は本文に入れず attachments に分ける (消すものは送る前にレコードの今の値で絞るため)。
        /// </summary>
        static JsonObject CreateBody(PleasanterConnection connection, PleasanterTableDefinition definition, IEnumerable<ConnectorColumnValue> values,
            bool isInsert, out Dictionary<string, PleasanterAttachments.Change> attachments)
        {
            var body = new JsonObject();
            attachments = new Dictionary<string, PleasanterAttachments.Change>(StringComparer.Ordinal);
            foreach (var item in values)
            {
                var name = item.ColumnName;
                var column = definition.FindColumn(name) ?? throw new PleasanterException($"Table '{definition.Name}' has no column '{name}'.");
                var value = item.Value is DBNull ? null : item.Value;
                if (column.Kind == PleasanterColumnKind.Attachments)
                {
                    attachments[column.Name] = PleasanterAttachments.ParseChange(definition.Name, column.Name, value);
                    continue;
                }
                if (column.IsReadOnly)
                {
                    //作成では、プリザンターが自分で決める列 (版・作成者・更新者・作成日時・更新日時・残作業量) の値は送らない
                    //(レコードのコピーは、これらを表示しているフィールドの値も写して作成に乗せる)。キーの指定だけはエラー
                    if (isInsert && (value == null || !string.Equals(column.Name, definition.KeyColumn, StringComparison.Ordinal))) continue;
                    throw new PleasanterException($"Column '{name}' of Pleasanter table '{definition.Name}' is read-only (id, version, creator, updater, created / updated time or remaining work value) and cannot be written.");
                }
                if (isInsert && value == null) continue;
                //コメントは足すだけ (空は送らない。空を送っても消えない)
                if (column.Name == PleasanterTableDefinition.CommentsColumn && string.IsNullOrEmpty(value as string)) continue;
                var node = ToJson(connection, definition, column, value);
                if (column.HashName is { } hashName)
                {
                    if (body[hashName] is not JsonObject hash)
                    {
                        hash = new JsonObject();
                        body[hashName] = hash;
                    }
                    hash[column.Name] = node;
                }
                else
                {
                    body[column.Name] = node;
                }
            }
            return body;
        }

        // ---------------------------------------------------------------- 拡張 SQL

        /// <summary>
        /// 名前で呼ぶ処理を、プリザンターの拡張 SQL (api/extended/sql) として実行する。名前が拡張 SQL の名前 (Name)。
        /// 引数を Params に入れる (名前の先頭の @ と : は外す)。結果は最初の表の最初の行:
        /// 戻り値は先頭の列の値 (行が無ければ null)、出力は同じ名前 (先頭の @ と : は外す) の列の値 (無ければ null)。
        /// 拡張 SQL は書き込みとして扱う (やり直さない)。
        /// </summary>
        public async Task<ConnectorProcedureResult> CallProcedureAsync(ConnectorProcedureCall call)
        {
            var parameters = new JsonObject();
            foreach (var argument in call.Arguments)
                parameters[ParameterName(argument.Name)] = PleasanterValues.ToExtendedSqlParameter(argument.Value);

            var row = await _connection.ExecuteExtendedSqlAsync(call.Name.Trim(), parameters);
            return new ConnectorProcedureResult
            {
                ReturnValue = row?.FirstOrDefault().Value,
                OutputValues = call.OutputNames.Select(name => row?.FirstOrDefault(e => e.Name == ParameterName(name)).Value).ToArray(),
            };
        }

        static string ParameterName(string name) => name.TrimStart('@', ':');

        static JsonNode? ToJson(PleasanterConnection connection, PleasanterTableDefinition definition, PleasanterColumnDefinition column, object? value)
        {
            if (value == null)
            {
                return column.Kind switch
                {
                    PleasanterColumnKind.String => JsonValue.Create(string.Empty),
                    PleasanterColumnKind.Number => column.HashName == null && !column.IsNullable ? JsonValue.Create(0m) : null,
                    PleasanterColumnKind.Date or PleasanterColumnKind.DateTime => JsonValue.Create(Format(connection.Settings.EmptyDate)),
                    PleasanterColumnKind.Bool => JsonValue.Create(false),
                    _ => null,
                };
            }
            if (!PleasanterValues.TryConvert(column.Kind, value, out var converted))
                throw new PleasanterException($"The value '{Convert.ToString(value, CultureInfo.InvariantCulture)}' cannot be written to column '{column.Name}' of Pleasanter table '{definition.Name}' ({column.Kind}).", PleasanterErrorKind.InvalidRequest);
            return converted switch
            {
                decimal d => JsonValue.Create(d),
                DateTime dt => JsonValue.Create(Format(dt)),
                bool b => JsonValue.Create(b),
                _ => JsonValue.Create((string)converted),
            };
        }

        //秒まで (プリザンターは秒より細かい値を返さない)
        static string Format(DateTime value) => value.ToString(PleasanterValues.DateTimeFormat, CultureInfo.InvariantCulture);
    }
}

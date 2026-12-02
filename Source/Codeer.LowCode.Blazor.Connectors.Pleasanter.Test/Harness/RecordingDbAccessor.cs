using Codeer.LowCode.Blazor.DataIO.Db;
using Codeer.LowCode.Blazor.DataIO.Db.Definition;
using Codeer.LowCode.Blazor.DbAccess;
using Codeer.LowCode.Blazor.SystemSettings;
using System.Data;
using System.Data.Common;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Harness
{
    /// <summary>
    /// 本体に渡すアクセサ (コネクターを渡した DbAccessor: <c>new RecordingDbAccessor { Connectors = [connector] }</c>)。
    /// コネクターのデータソースは DbAccessor のまま (SQL は例外)。それ以外のデータソースは DB に行かず、呼ばれたことを "メソッド:データソース" で記録するだけ。
    /// </summary>
    public class RecordingDbAccessor : DbAccessor, IDbAccessor
    {
        public RecordingDbAccessor() : base(Array.Empty<DataSource>()) { }

        public List<string> Calls { get; } = new();

        /// <summary>データソースを引数に取る呼び出し (トランザクションの開始・確定などを除く)。</summary>
        public List<string> DataSourceCalls => Calls.Where(e => e.Contains(':')).ToList();

        void Record(string method, string? dataSource = null) => Calls.Add(dataSource == null ? method : $"{method}:{dataSource}");

        bool IsConnector(string dataSource) => GetConnector(dataSource) != null;

        //DbAccessor の表の定義のキャッシュは static なので使わない (テストごとに定義を読み直す)
        public override DbTableDefinitionCache? DbTableDefinitionCache => null;

        public override DataSource? GetDataSource(string dataSource)
        {
            if (IsConnector(dataSource)) return base.GetDataSource(dataSource);
            Record(nameof(GetDataSource), dataSource);
            return new DataSource { Name = dataSource, DataSourceType = DataSourceType.SQLite, ConnectionString = "Data Source=inner.db" };
        }

        public override void StartTransaction()
        {
            Record(nameof(StartTransaction));
            base.StartTransaction();
        }

        public override Task CommitAsync()
        {
            Record(nameof(CommitAsync));
            return base.CommitAsync();
        }

        public async Task RollbackAsync()
        {
            Record(nameof(RollbackAsync));
            await base.ClearAsync();
        }

        public override ValueTask DisposeAsync()
        {
            Record(nameof(DisposeAsync));
            return base.DisposeAsync();
        }

        public override DbConnection GetConnection(string dataSourceName)
        {
            if (IsConnector(dataSourceName)) return base.GetConnection(dataSourceName);
            Record(nameof(GetConnection), dataSourceName);
            throw new NotSupportedException("inner");
        }

        public override IDbTransaction? GetTransaction(string dataSourceName)
        {
            if (IsConnector(dataSourceName)) return base.GetTransaction(dataSourceName);
            Record(nameof(GetTransaction), dataSourceName);
            return null;
        }

        public override Task<List<IDictionary<string, object>>> QueryAsync(string dataSourceName, string query, Dictionary<string, ParamAndRawDbTypeName> args)
        {
            if (IsConnector(dataSourceName)) return base.QueryAsync(dataSourceName, query, args);
            Record(nameof(QueryAsync), dataSourceName);
            return Task.FromResult(new List<IDictionary<string, object>> { new Dictionary<string, object> { ["inner"] = "row" } });
        }

        public override Task<int> ExecuteAsync(string dataSourceName, string query, Dictionary<string, object?> args)
        {
            if (IsConnector(dataSourceName)) return base.ExecuteAsync(dataSourceName, query, args);
            Record(nameof(ExecuteAsync), dataSourceName);
            return Task.FromResult(7);
        }

        public override Task<string> InsertAsync(string dataSourceName, string query, Dictionary<string, object?> args)
        {
            if (IsConnector(dataSourceName)) return base.InsertAsync(dataSourceName, query, args);
            Record(nameof(InsertAsync), dataSourceName);
            return Task.FromResult("inner-id");
        }

        public Task<List<DbTableDefinition>?> GetCustomTableDefinitionsAsync(string dataSourceName)
        {
            if (IsConnector(dataSourceName)) return Task.FromResult<List<DbTableDefinition>?>(null);
            Record(nameof(GetCustomTableDefinitionsAsync), dataSourceName);
            return Task.FromResult<List<DbTableDefinition>?>(new() { new DbTableDefinition { Name = "inner_table" } });
        }

        public Task<DbTableDefinition?> GetCustomTableDefinitionsAsync(string dataSourceName, string tableNames)
        {
            if (IsConnector(dataSourceName)) return Task.FromResult<DbTableDefinition?>(null);
            Record(nameof(GetCustomTableDefinitionsAsync) + "1", dataSourceName);
            return Task.FromResult<DbTableDefinition?>(new DbTableDefinition { Name = tableNames });
        }

        public override object? ConvertFieldValueToDbValue(string dataSourceName, string rawDbTypeName, object? value)
        {
            if (IsConnector(dataSourceName)) return base.ConvertFieldValueToDbValue(dataSourceName, rawDbTypeName, value);
            Record(nameof(ConvertFieldValueToDbValue), dataSourceName);
            return "inner-converted";
        }

        public object? ConvertDbValueToFieldValue(string dataSourceName, object dbValue, Type fieldType)
        {
            if (IsConnector(dataSourceName)) return null;
            Record(nameof(ConvertDbValueToFieldValue), dataSourceName);
            return "inner-converted";
        }

        public override Task<DbSqlCommandResult> ExecuteSqlCommandAsync(string dataSourceName, DbSqlCommand command)
        {
            if (IsConnector(dataSourceName)) return base.ExecuteSqlCommandAsync(dataSourceName, command);
            Record(nameof(ExecuteSqlCommandAsync), dataSourceName);
            return Task.FromResult(new DbSqlCommandResult { ReturnValue = 1 });
        }
    }
}

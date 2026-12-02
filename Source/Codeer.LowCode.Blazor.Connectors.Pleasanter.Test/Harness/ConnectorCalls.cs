using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.DataIO.Connectors;
using System.Globalization;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Harness
{
    /// <summary>コネクターの口を直接呼ぶ道具 (本体の ModuleDataIO を通さない呼び出し。本体が渡すのと同じ形の部品を組む)。</summary>
    public static class ConnectorCalls
    {
        static List<ConnectorColumnValue> Values((string Column, object? Value)[] values)
            => values.Select(e => new ConnectorColumnValue { ColumnName = e.Column, Value = e.Value }).ToList();

        /// <summary>1 行足す。key は Id の列。戻り値は足した行の Id の文字。</summary>
        public static async Task<string> InsertAsync(this PleasanterConnector connector, string table, string key, params (string Column, object? Value)[] values)
        {
            var result = await connector.InsertAsync(new ConnectorInsertCommand { TableName = table, Values = Values(values), KeyColumnNames = { key } });
            return Convert.ToString(result.KeyValues.Single(), CultureInfo.InvariantCulture)!;
        }

        /// <summary>1 行書き換える。戻り値は書き換えたか。</summary>
        public static async Task<bool> UpdateAsync(this PleasanterConnector connector, string table, string key, object id, params (string Column, object? Value)[] values)
            => (await connector.UpdateAsync(new ConnectorUpdateCommand { TableName = table, Values = Values(values), Key = { new ConnectorColumnValue { ColumnName = key, Value = id } } })).IsUpdated;

        /// <summary>1 行消す。</summary>
        public static Task DeleteAsync(this PleasanterConnector connector, string table, string key, object id)
            => connector.DeleteAsync(new ConnectorDeleteCommand { TableName = table, Key = { new ConnectorColumnValue { ColumnName = key, Value = id } } });

        /// <summary>列と値の比較 1 つで行を読み、key の列の値の文字を返す (key の昇順)。</summary>
        public static async Task<List<string>> SelectIdsAsync(this PleasanterConnector connector, string table, string key, string column, ConnectorComparison comparison, object value)
        {
            var result = await connector.SelectAsync(new ConnectorSelectQuery
            {
                Source = new ConnectorRowSource
                {
                    TableName = table,
                    Where = new ConnectorCompareCondition { Column = new ConnectorColumnRef { Name = column }, Comparison = comparison, Value = value },
                },
                Columns = { new ConnectorColumnRef { Name = key } },
                OrderBy = { new ConnectorColumnOrder { Column = new ConnectorColumnRef { Name = key } } },
            });
            return result.Rows.Select(e => Convert.ToString(e[0], CultureInfo.InvariantCulture)!).ToList();
        }

        public static ConnectorComparison Comparison(string op) => op switch
        {
            "=" => ConnectorComparison.Equal,
            "<>" => ConnectorComparison.NotEqual,
            "<" => ConnectorComparison.LessThan,
            "<=" => ConnectorComparison.LessThanOrEqual,
            ">" => ConnectorComparison.GreaterThan,
            ">=" => ConnectorComparison.GreaterThanOrEqual,
            _ => throw new ArgumentException(op),
        };
    }
}

using System.Text.Json;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.SystemSettings;

// デザインのプロジェクトのメタ情報 (ServerFiles の pleasanter.<データソース名>.metadata.json) を、プリザンターから取り直して書く。
// デザイナのメニュー「Tools > プリザンターのメタ情報を更新」と同じことを、画面なしで行う (Data/setup-demo.ps1 が呼ぶ)。
// 使い方: UpdateMetadata <デザインのフォルダ>
// 接続文字列は、そのフォルダの designer.settings.Development.json の ConnectionStrings:Pleasanter を使う。
if (args.Length != 1)
{
    Console.Error.WriteLine("使い方: UpdateMetadata <デザインのフォルダ>");
    return 2;
}

var designDirectory = Path.GetFullPath(args[0]);
var settingsPath = Path.Combine(designDirectory, "designer.settings.Development.json");
if (!File.Exists(settingsPath))
{
    Console.Error.WriteLine($"デザイナの設定がありません: {settingsPath}");
    return 1;
}

using var settings = JsonDocument.Parse(File.ReadAllText(settingsPath));
if (!settings.RootElement.TryGetProperty("ConnectionStrings", out var connectionStrings)
    || !connectionStrings.TryGetProperty("Pleasanter", out var connectionString)
    || string.IsNullOrWhiteSpace(connectionString.GetString()))
{
    Console.Error.WriteLine("デザイナの設定に ConnectionStrings:Pleasanter がありません。");
    return 1;
}

var dataSource = new DataSource
{
    Name = "Pleasanter",
    DataSourceType = DataSourceType.Connector,
    ConnectionString = connectionString.GetString()!,
};
var connection = PleasanterConnection.FromDataSources([dataSource]).Single();
await PleasanterMetadataFile.UpdateAsync(connection, designDirectory);
Console.WriteLine("メタ情報を更新しました。");
return 0;

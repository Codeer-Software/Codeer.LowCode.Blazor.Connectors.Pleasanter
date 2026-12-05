using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.DesignerTest.Harness
{
    /// <summary>
    /// テスト 1 つ分の一時フォルダ: 空のデザインプロジェクト (プリザンターのデータソースだけ)。
    /// プリザンターのサーバーは使わない。メタ情報「あり」は ServerFiles にメタ情報のファイルを置いて作る。
    /// </summary>
    public sealed class DesignProject : IDisposable
    {
        public const string DataSourceName = "Pleasanter";
        public const string TableName = "Customers";

        public string Root { get; }
        public string Directory { get; }
        public string ProjectFile => Path.Combine(Directory, "app.clprj");

        /// <summary>Source フォルダ (Source/&lt;テスト&gt;/bin/&lt;構成&gt;/&lt;TFM&gt;/ から 4 つ上)。</summary>
        public static string SourceDirectory => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        //メタ情報のファイルはプロジェクトのサーバー専用ファイル
        public string MetadataFile => Path.Combine(Directory, "ServerFiles", $"pleasanter.{DataSourceName}.metadata.json");

        /// <param name="url">接続文字列の Url (要求が来ないことを確かめるための、このマシンのポート)。</param>
        public DesignProject(string url)
        {
            Root = Path.Combine(Path.GetTempPath(), "PleasanterDesignerTest", Guid.NewGuid().ToString("N"));
            //フォルダ名はデザイナのタイトル (": App") で開けたことを確かめるのに使う
            Directory = Path.Combine(Root, "App");
            System.IO.Directory.CreateDirectory(Directory);
            foreach (var folder in new[] { "Modules", "PageFrames", "Enums", "Resources" })
                System.IO.Directory.CreateDirectory(Path.Combine(Directory, folder));

            //Versions は Example/Design と同じにする (無いと、開くときにデザインの移行のモーダルが出る)
            var example = JsonNode.Parse(File.ReadAllText(Path.Combine(SourceDirectory, "Example", "Design", "app.clprj")))!;
            WriteJson("app.clprj", new JsonObject
            {
                ["OmitDefaultValues"] = true,
                ["Versions"] = example["Versions"]!.DeepClone(),
            });
            WriteJson("designer.settings.json", new JsonObject
            {
                ["DataSources"] = new JsonArray(new JsonObject
                {
                    ["Name"] = DataSourceName,
                    ["DataSourceType"] = "Connector",
                }),
                ["FileStorageNames"] = new JsonArray(),
            });
            //API キーは架空の値 (プリザンターには送らない)
            ConnectionString = $"Provider=Pleasanter;Url={url};ApiKey=dummy-api-key;Sites={TableName}:215";
            WriteConnectionString(ConnectionString);
            WriteModule("Customer");
        }

        /// <summary>正しい接続文字列 (表は Customers の 1 つ)。</summary>
        public string ConnectionString { get; }

        /// <summary>designer.settings.Development.json のプリザンターの接続文字列を書く。</summary>
        public void WriteConnectionString(string connectionString)
            => WriteJson("designer.settings.Development.json", new JsonObject
            {
                ["ConnectionStrings"] = new JsonObject
                {
                    [DataSourceName] = connectionString,
                },
            });

        /// <summary>Customers を使うモジュール (Id のフィールドと会社名だけ)。</summary>
        void WriteModule(string moduleName)
            => WriteJson(Path.Combine("Modules", moduleName + ".mod.json"), new JsonObject
            {
                ["Name"] = moduleName,
                ["DataSourceName"] = DataSourceName,
                ["DbTable"] = TableName,
                ["Fields"] = new JsonArray(
                    new JsonObject
                    {
                        ["DbColumn"] = "ResultId",
                        ["Name"] = "Id",
                        ["TypeFullName"] = "Codeer.LowCode.Blazor.Repository.Design.IdFieldDesign",
                    },
                    new JsonObject
                    {
                        ["DbColumn"] = "Title",
                        ["Name"] = "Name",
                        ["TypeFullName"] = "Codeer.LowCode.Blazor.Repository.Design.TextFieldDesign",
                    }),
            });

        /// <summary>メタ情報のファイル (PleasanterMetadataFile の形式。Customers の表 1 つ) を ServerFiles に置く (デザイナを開く前に呼ぶ)。</summary>
        public void WriteMetadataFile()
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(MetadataFile)!);
            File.WriteAllText(MetadataFile, $$"""
                {
                  "Tables": [
                    {
                      "Name": "{{TableName}}",
                      "SiteId": 215,
                      "ReferenceType": "Results",
                      "Key": "ResultId",
                      "TitleIsRaw": true,
                      "Columns": [
                        { "Name": "ResultId", "Kind": "Number", "ReadOnly": true, "Nullable": false },
                        { "Name": "Title", "Kind": "String", "ReadOnly": false, "Nullable": true, "LabelText": "会社名" }
                      ]
                    }
                  ]
                }
                """);
        }

        void WriteJson(string name, JsonNode node)
            => File.WriteAllText(Path.Combine(Directory, name), node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        /// <summary>前回開いていたタブの復元を止める。</summary>
        public void CleanIdeState()
        {
            var ide = Path.Combine(Directory, ".ide");
            if (System.IO.Directory.Exists(ide)) System.IO.Directory.Delete(ide, true);
        }

        public void Dispose()
        {
            try
            {
                if (System.IO.Directory.Exists(Root)) System.IO.Directory.Delete(Root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

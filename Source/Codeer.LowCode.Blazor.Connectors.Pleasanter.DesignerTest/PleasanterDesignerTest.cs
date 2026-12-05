using Codeer.LowCode.Blazor.Connectors.Pleasanter.DesignerTest.Drivers;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.DesignerTest.Harness;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.DesignerTest
{
    /// <summary>
    /// デザイナ (Example/LowCodeApp.Designer) を起動して、メタ情報の更新の案内 (デザインチェック) を確かめる。
    /// プリザンターのサーバーは使わない (接続文字列の Url は接続を受けてすぐ切るだけのポート。接続が来ないことも確かめる)。
    /// メタ情報「あり」は、プロジェクトの ServerFiles にメタ情報のファイルを置いて作る。
    /// </summary>
    [NonParallelizable]
    public class PleasanterDesignerTest
    {
        const string DataSource = DesignProject.DataSourceName;
        static readonly TimeSpan LaunchLimit = TimeSpan.FromSeconds(120);
        static readonly TimeSpan Timeout = DesignerDriver.DefaultTimeout;

        ConnectionCounter _pleasanter = null!;
        DesignProject _project = null!;
        readonly List<DesignerDriver> _designers = new();

        [SetUp]
        public void SetUp()
        {
            _pleasanter = new ConnectionCounter();
            _project = new DesignProject(_pleasanter.Url);
        }

        [TearDown]
        public void TearDown()
        {
            //このテストが起動したデザイナだけを止める
            foreach (var designer in _designers) designer.Dispose();
            _designers.Clear();
            _pleasanter.Dispose();
            _project.Dispose();
        }

        DesignerDriver Launch()
        {
            _project.CleanIdeState();
            var designer = DesignerDriver.Launch(_project.ProjectFile, LaunchLimit);
            _designers.Add(designer);
            designer.SuspendFileWatcher();
            //開いた直後の非同期の処理が落ち着くのを待つ
            Thread.Sleep(2000);
            return designer;
        }

        [Test]
        public void メタ情報のファイルが無いとデザインチェックに更新の案内が1件出て行のダブルクリックでエラーにならない()
        {
            var designer = Launch();
            Assert.That(designer.GetTables(DataSource), Is.Empty);
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty, "開いたときにモーダルは出ない");

            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("デザインチェック: " + e);
            //本体の「表が無い」1 件と、データソースごとのメタ情報の更新の案内 (このコネクター) 1 件
            Assert.That(check, Has.Count.EqualTo(2));
            Assert.That(check, Has.One.Contains(" Customer: ").And.Contains($"'{DesignProject.TableName}'").And.Contains($"'{DataSource}'"));
            Assert.That(check, Has.One.EqualTo("AppSettingsDesignCheckInfo : " + MissingMetadataMessage(DataSource))
                .Or.EqualTo("AppSettingsDesignCheckInfo : " + MissingMetadataMessageEnglish(DataSource)));
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty);

            //メニューの Design Check と同じ入口で出力の一覧に出し、案内の行をダブルクリックする (位置を持たない指摘。全体設定のタブが開くだけで、エラーにならない)
            var rows = designer.RunDesignCheckToOutput(2);
            foreach (var e in rows) TestContext.WriteLine($"出力の一覧: [{e.CheckerType}] [{e.Position}] {e.Detail}");
            var index = rows.FindIndex(e => e.Detail == MissingMetadataMessage(DataSource) || e.Detail == MissingMetadataMessageEnglish(DataSource));
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "案内が出力の一覧にある");
            Assert.That(rows[index].CheckerType, Is.EqualTo("AppSettings"));
            Assert.That(rows[index].Position, Is.Empty, "位置の欄は空");
            Assert.That(designer.IsAppSettingsEditorOpen(), Is.False, "ダブルクリックの前は全体設定のタブは開いていない");
            designer.DoubleClickOutputRow(index);
            designer.WaitFor(designer.IsAppSettingsEditorOpen, Timeout, "app settings editor opened");
            Thread.Sleep(1000);
            Assert.That(designer.HasExited, Is.False);
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty, "ダブルクリックでエラーのモーダルが出ない");
            Assert.That(designer.CurrentToast, Is.Null, "エラーのトーストが出ない");
            Assert.That(_pleasanter.ConnectionCount, Is.EqualTo(0), "プリザンターには取りに行かない");
        }

        [Test]
        public void メタ情報のファイルがあるとデザインチェックに案内が出ない()
        {
            _project.WriteMetadataFile();
            var designer = Launch();

            Assert.That(designer.GetTables(DataSource).Select(e => e.Name), Is.EquivalentTo(new[] { DesignProject.TableName }));
            Assert.That(designer.RunDesignCheck(), Is.Empty);
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty);
            Assert.That(_pleasanter.ConnectionCount, Is.EqualTo(0), "プリザンターには取りに行かない");
        }

        [Test]
        public void Sitesが空のデータソースには案内が出ない()
        {
            //表を 1 つも書いていない (メタ情報を更新しても表は出ない)
            _project.WriteConnectionString(_project.ConnectionString.Replace($"Sites={DesignProject.TableName}:215", "Sites="));
            var designer = Launch();

            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("デザインチェック: " + e);
            Assert.That(check, Has.None.Contains(MissingMetadataMessage(DataSource)).And.None.Contains(MissingMetadataMessageEnglish(DataSource)));
            Assert.That(designer.HasExited, Is.False);
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty);
            Assert.That(_pleasanter.ConnectionCount, Is.EqualTo(0));
        }

        //ApiKey なし = 検証 (接続を作るとき) で落ちる / Sites の書き方の誤り = 読み取りで落ちる
        [TestCase("ApiKey=dummy-api-key;", "", "ApiKey")]
        [TestCase("Sites=Customers:215", "Sites=Customers", "Sites")]
        public void 接続文字列が誤りでも開けてデザインチェックに接続文字列の誤りが1件出て更新はエラーの表示になる(string from, string to, string item)
        {
            Assert.That(_project.ConnectionString, Does.Contain(from));
            _project.WriteConnectionString(_project.ConnectionString.Replace(from, to));
            var designer = Launch();
            Assert.That(designer.HasExited, Is.False, "プロジェクトを開ける");
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty, "開いたときにモーダルは出ない");
            if (designer.CurrentToast != null)
            {
                var toast = designer.ReadCurrentToast();
                TestContext.WriteLine($"開いたときのトースト: [{(toast.IsSuccess ? "成功" : "失敗")}] {toast.Message}");
            }

            var check = designer.RunDesignCheck();
            foreach (var e in check) TestContext.WriteLine("デザインチェック: " + e);
            //接続文字列の誤りが 1 件 (理由に項目名)。メタ情報の更新の案内は出さない (更新しても直らない)
            var errors = check.Where(e => e.StartsWith("AppSettingsDesignCheckInfo : " + SettingsErrorPrefix(DataSource), StringComparison.Ordinal)
                || e.StartsWith("AppSettingsDesignCheckInfo : " + SettingsErrorPrefixEnglish(DataSource), StringComparison.Ordinal)).ToList();
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.Contain(item));
            Assert.That(errors[0], Does.Not.Contain("dummy-api-key"), "API キーを出さない");
            Assert.That(check, Has.None.Contains(MissingMetadataMessage(DataSource)).And.None.Contains(MissingMetadataMessageEnglish(DataSource)));

            //出力の一覧の行をダブルクリックしても、エラーにならない (全体設定のタブが開く)
            var rows = designer.RunDesignCheckToOutput(check.Count);
            foreach (var e in rows) TestContext.WriteLine($"出力の一覧: [{e.CheckerType}] [{e.Position}] {e.Detail}");
            var index = rows.FindIndex(e => e.Detail.StartsWith(SettingsErrorPrefix(DataSource), StringComparison.Ordinal) || e.Detail.StartsWith(SettingsErrorPrefixEnglish(DataSource), StringComparison.Ordinal));
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            Assert.That(rows[index].CheckerType, Is.EqualTo("AppSettings"));
            designer.DoubleClickOutputRow(index);
            designer.WaitFor(designer.IsAppSettingsEditorOpen, Timeout, "app settings editor opened");
            Thread.Sleep(1000);
            Assert.That(designer.HasExited, Is.False);
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty, "ダブルクリックでエラーのモーダルが出ない");

            //Tools のメニューで更新しても落ちない (エラーのメッセージが出る)
            designer.ClickExtensionMenu(UpdateMenu);
            var message = designer.WaitForMessageWindowAndClose(Timeout);
            TestContext.WriteLine("更新のエラー: " + message);
            Assert.That(message, Does.Contain(item));
            Assert.That(designer.HasExited, Is.False);
            Assert.That(designer.GetOtherVisibleWindows(), Is.Empty);
            Assert.That(File.Exists(_project.MetadataFile), Is.False);
            Assert.That(_pleasanter.ConnectionCount, Is.EqualTo(0));
        }

        static readonly string[] UpdateMenu = { "プリザンターのメタ情報を更新", "Update Pleasanter Metadata" };

        static string SettingsErrorPrefix(string dataSource)
            => $"プリザンターのデータソース '{dataSource}' の接続文字列に誤りがあります: ";

        static string SettingsErrorPrefixEnglish(string dataSource)
            => $"The connection string of the Pleasanter data source '{dataSource}' is invalid: ";

        static string MissingMetadataMessage(string dataSource)
            => $"プリザンターのデータソース '{dataSource}' のメタ情報がありません。メニューの Tools > プリザンターのメタ情報を更新 を実行してください。";

        static string MissingMetadataMessageEnglish(string dataSource)
            => $"There is no Pleasanter metadata for the data source '{dataSource}'. Run Tools > Update Pleasanter Metadata.";
    }
}

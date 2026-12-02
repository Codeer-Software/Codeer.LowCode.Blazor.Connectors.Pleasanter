using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.DataIO.Connectors;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Live
{
    /// <summary>
    /// 実物のプリザンターの拡張 SQL を、名前で呼ぶ処理 (コネクターの CallProcedureAsync) として実行する。プリザンター側に ClbConnectorTestEcho
    /// (Text をそのまま・Number に 1 を足した NumberPlusOne・利用者の UserId を返す) と ClbWhoAmI (本人の TenantId / UserId を返す) を
    /// API から使える (Api: true) ように置いておく。無ければ Ignore。
    /// </summary>
    public class LiveExtendedSqlTest
    {
        static async Task<ConnectorProcedureResult> CallAsync(ConnectorProcedureCall call)
        {
            try
            {
                return await new LiveHarness().Connector.CallProcedureAsync(call);
            }
            catch (PleasanterException e) when (e.StatusCode is { } status && 300 <= (int)status && (int)status < 400)
            {
                Assert.Ignore($"The extended SQL '{call.Name}' is not usable on this Pleasanter: {e.Message}");
                throw;
            }
        }

        [Test]
        public async Task 拡張SQLにパラメータを渡し結果の列を受け取る()
        {
            var result = await CallAsync(new ConnectorProcedureCall
            {
                Name = "ClbConnectorTestEcho",
                Arguments =
                {
                    new ConnectorProcedureArgument { Name = "@Text", Value = "abc 'テスト'" },
                    new ConnectorProcedureArgument { Name = "@Number", Value = 41.5m },
                },
                OutputNames = { "@Text", "@NumberPlusOne", "@UserId" },
            });

            //戻り値は最初の行の先頭の列 (Text) の値
            Assert.That(result.ReturnValue, Is.EqualTo("abc 'テスト'"));
            Assert.That(result.Outputs["@Text"], Is.EqualTo("abc 'テスト'"));
            Assert.That(result.Outputs["@NumberPlusOne"], Is.EqualTo(42.5m));
            Assert.That(result.Outputs["@UserId"], Is.EqualTo(LiveFixture.ApiUserId));
        }

        [Test]
        public async Task 拡張SQLの戻り値は最初の列()
        {
            var result = await CallAsync(new ConnectorProcedureCall { Name = "ClbWhoAmI", OutputNames = { "UserId" } });

            Assert.That(result.ReturnValue, Is.Not.Null);
            Assert.That(result.Outputs["UserId"], Is.EqualTo(LiveFixture.ApiUserId));
        }

        [Test]
        public void 無い拡張SQLは結果不明のエラー()
        {
            var e = Assert.ThrowsAsync<PleasanterException>(() => new LiveHarness().Connector.CallProcedureAsync(new ConnectorProcedureCall { Name = "ClbNoSuchExtendedSql" }))!;
            Assert.That(e.Kind, Is.EqualTo(PleasanterErrorKind.WriteResultUnknown));
        }
    }
}

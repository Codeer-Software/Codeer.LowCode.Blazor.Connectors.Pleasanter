using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Harness;
using Codeer.LowCode.Blazor.DataIO;
using Codeer.LowCode.Blazor.DataIO.Connectors;
using Codeer.LowCode.Blazor.DataIO.Db;
using Codeer.LowCode.Blazor.DesignLogic;
using Codeer.LowCode.Blazor.Repository;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Design;
using System.Net;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test
{
    /// <summary>
    /// ExecuteSqlField のストアドプロシージャ → 本体の「名前で呼ぶ処理」の口 (IDataSourceProcedureConnector) → プリザンターの拡張 SQL (api/extended/sql)。
    /// SQL 文は本体が断る (プリザンターに届かない)。
    /// </summary>
    public class ExtendedSqlTest
    {
        FakeHarness _h = null!;

        [SetUp]
        public void SetUp() => _h = new FakeHarness();

        void Respond(JsonObject row)
            => _h.Fake.Override(e => e.Path == "/api/extended/sql", _ => FakePleasanter.Json(HttpStatusCode.OK, new JsonObject
            {
                ["Id"] = 0,
                ["StatusCode"] = 200,
                ["Response"] = new JsonObject { ["Data"] = new JsonObject { ["Table"] = new JsonArray(row) } },
            }.ToJsonString()));

        void RespondNoRow()
            => _h.Fake.Override(e => e.Path == "/api/extended/sql", _ => FakePleasanter.Json(HttpStatusCode.OK,
                "{\"Id\":0,\"StatusCode\":200,\"Response\":{\"Data\":{\"Table\":[]}}}"));

        //表を持たないモジュール。ボタン (Standalone) で拡張 SQL を呼ぶ。引数・出力・戻り値はフィールドの DbColumn と同じ名前のパラメータ
        static void AddProcModule(DesignData d, ExecuteSqlCommandType commandType)
        {
            var proc = new ModuleDesign { Name = "Proc", DataSourceName = TestDesign.DataSourceName };
            proc.Fields.Add(new TextFieldDesign { Name = "Text", DbColumn = "Text" });
            proc.Fields.Add(new NumberFieldDesign { Name = "Number", DbColumn = "Number" });
            proc.Fields.Add(new TextFieldDesign { Name = "Out", DbColumn = "Out" });
            proc.Fields.Add(new TextFieldDesign { Name = "Rv", DbColumn = "Rv" });
            var exec = new ExecuteSqlFieldDesign { Name = "Exec", Timing = ExecuteSqlTiming.Standalone };
            exec.ExecuteSqlSetting.CommandType = commandType;
            exec.ExecuteSqlSetting.MethodType = ExecuteSqlMethodType.NonQuery;
#pragma warning disable CS0612 //実行時にファイルから読む SQL の入れ物 (拡張 SQL の名前)。テストでは直接入れる
            exec.ExecuteSqlSetting.SqlText = " ClbConnectorTestEcho ";
#pragma warning restore CS0612
            exec.ExecuteSqlSetting.Parameters.Add(new DbParameterSetting { Name = "Text" });
            exec.ExecuteSqlSetting.Parameters.Add(new DbParameterSetting { Name = "Number", DbParameterDirection = DbParameterDirection.InputOutput });
            exec.ExecuteSqlSetting.Parameters.Add(new DbParameterSetting { Name = "Out", DbParameterDirection = DbParameterDirection.Output });
            exec.ExecuteSqlSetting.Parameters.Add(new DbParameterSetting { Name = "Rv", DbParameterDirection = DbParameterDirection.ReturnValue });
            proc.Fields.Add(exec);
            ((IEditableModuleDesign)d.Modules).Add(proc);
        }

        static ModuleSubmitData ProcSubmit()
        {
            var data = new ModuleData { Name = "Proc" };
            data.Fields["Text"] = new TextFieldData { Value = "abc" };
            data.Fields["Number"] = new NumberFieldData { Value = 41.5m };
            data.Fields["Out"] = new TextFieldData();
            data.Fields["Rv"] = new TextFieldData();
            return new ModuleSubmitData { ModuleName = "Proc", CurrentEditingData = data };
        }

        [Test]
        public async Task モジュールの保存からExecuteSqlFieldの拡張SQLが走る()
        {
            _h = new FakeHarness(editDesign: d => AddProcModule(d, ExecuteSqlCommandType.StoredProcedure));
            Respond(new JsonObject { ["Text"] = "abc", ["Number"] = 42.5m, ["Out"] = "o" });

            var result = (await _h.IO.SubmitWithTransactionAsync(new() { ProcSubmit() })).Single();
            Assert.That(result.ExceptionMessage, Is.Null.Or.Empty);

            var body = _h.Fake.Requests.Single().Json;
            Assert.That(body["Name"]!.GetValue<string>(), Is.EqualTo("ClbConnectorTestEcho"), "前後の空白は除く");
            Assert.That(body["Params"]!.ToJsonString(), Is.EqualTo("{\"Text\":\"abc\",\"Number\":41.5}"), "出力と戻り値のパラメータは送らない");

            //出力は同じ名前の列の値、方向が戻り値のパラメータは先頭の列の値を受けて、保存の結果のフィールドに戻る
            var returned = result.CurrentEditingData!;
            Assert.That(((NumberFieldData)returned.Fields["Number"]).Value, Is.EqualTo(42.5m));
            Assert.That(((TextFieldData)returned.Fields["Out"]).Value, Is.EqualTo("o"));
            Assert.That(((TextFieldData)returned.Fields["Rv"]).Value, Is.EqualTo("abc"));
            Assert.That(_h.Accessor.DataSourceCalls, Is.Empty);
        }

        [Test]
        public async Task SQL文のExecuteSqlFieldは保存で断る()
        {
            _h = new FakeHarness(editDesign: d => AddProcModule(d, ExecuteSqlCommandType.Sql));
            var result = (await _h.IO.SubmitWithTransactionAsync(new() { ProcSubmit() })).Single();
            Assert.That(result.ExceptionMessage, Is.Not.Null.And.Not.Empty);
            Assert.That(_h.Fake.Requests, Is.Empty);
            Assert.That(_h.Accessor.DataSourceCalls, Is.Empty);
        }

        [Test]
        public async Task 名前とパラメータとAPIキーを送り最初の行を返す()
        {
            Respond(new JsonObject { ["Text"] = "abc", ["NumberPlusOne"] = 42.5m, ["UserId"] = 1 });
            var result = await _h.Connector.CallProcedureAsync(new ConnectorProcedureCall
            {
                Name = " ClbConnectorTestEcho ",
                Arguments =
                {
                    new ConnectorProcedureArgument { Name = "@Text", Value = "abc" },
                    new ConnectorProcedureArgument { Name = "Number", Value = 41.5m },
                    new ConnectorProcedureArgument { Name = "Day", Value = new DateTime(2026, 11, 2, 10, 30, 0) },
                    new ConnectorProcedureArgument { Name = ":Date", Value = new DateOnly(2026, 11, 3) },
                    new ConnectorProcedureArgument { Name = "Time", Value = new TimeOnly(9, 5, 7) },
                    new ConnectorProcedureArgument { Name = "Flag", Value = true },
                    new ConnectorProcedureArgument { Name = "Nothing", Value = null },
                    new ConnectorProcedureArgument { Name = "@UserId", Value = 9 },
                },
                OutputNames = { "NumberPlusOne", "@UserId", "Missing" },
            });

            var request = _h.Fake.Requests.Single();
            Assert.That(request.Url, Is.EqualTo(FakePleasanter.Url + "api/extended/sql"));
            var body = request.Json;
            Assert.That(body["ApiKey"]!.GetValue<string>(), Is.EqualTo(FakePleasanter.ApiKey));
            Assert.That(body["Name"]!.GetValue<string>(), Is.EqualTo("ClbConnectorTestEcho"));
            Assert.That(body["Params"]!.ToJsonString(), Is.EqualTo(
                "{\"Text\":\"abc\",\"Number\":41.5,\"Day\":\"2026-11-02T10:30:00\",\"Date\":\"2026-11-03T00:00:00\",\"Time\":\"09:05:07\",\"Flag\":true,\"Nothing\":null,\"UserId\":9}"));

            //戻り値は最初の行の先頭の列の値 (件数は分からない)
            Assert.That(result.ReturnValue, Is.EqualTo("abc"));
            Assert.That(result.Outputs["NumberPlusOne"], Is.EqualTo(42.5m));
            Assert.That(result.Outputs["@UserId"], Is.EqualTo(1L));
            Assert.That(result.Outputs["Missing"], Is.Null);
        }

        static ConnectorProcedureCall Call(params string[] outputNames)
        {
            var call = new ConnectorProcedureCall { Name = "ClbConnectorTestEcho" };
            call.OutputNames.AddRange(outputNames);
            return call;
        }

        [Test]
        public async Task 戻り値は最初の列の値()
        {
            Respond(new JsonObject { ["UserId"] = 1, ["Name"] = "x" });
            Assert.That((await _h.Connector.CallProcedureAsync(Call())).ReturnValue, Is.EqualTo(1L));
        }

        [Test]
        public async Task 行が無ければ戻り値も出力もnull()
        {
            RespondNoRow();
            var result = await _h.Connector.CallProcedureAsync(Call("UserId"));
            Assert.That(result.ReturnValue, Is.Null);
            Assert.That(result.Outputs["UserId"], Is.Null);
        }

        [Test]
        public async Task コネクターの口を直接呼ぶ()
        {
            Respond(new JsonObject { ["Text"] = "abc", ["UserId"] = 1 });
            var result = await _h.Connector.CallProcedureAsync(new ConnectorProcedureCall
            {
                Name = "ClbConnectorTestEcho",
                Arguments = { new ConnectorProcedureArgument { Name = "@Text", Value = "abc" } },
                OutputNames = { "@UserId", ":Text", "Missing" },
            });

            var body = _h.Fake.Requests.Single().Json;
            Assert.That(body["Name"]!.GetValue<string>(), Is.EqualTo("ClbConnectorTestEcho"));
            Assert.That(body["Params"]!.ToJsonString(), Is.EqualTo("{\"Text\":\"abc\"}"));
            Assert.That(result.ReturnValue, Is.EqualTo("abc"));
            Assert.That(result.Outputs, Has.Count.EqualTo(3));
            Assert.That(result.Outputs["@UserId"], Is.EqualTo(1L));
            Assert.That(result.Outputs[":Text"], Is.EqualTo("abc"));
            Assert.That(result.Outputs["Missing"], Is.Null);
        }

        [Test]
        public void リダイレクトは結果不明でやり直さない()
        {
            _h.Fake.Override(e => e.Path == "/api/extended/sql", _ =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.Found);
                response.Headers.Location = new Uri(FakePleasanter.Url + "errors/badrequest");
                return response;
            }, 10);
            var e = Assert.ThrowsAsync<PleasanterException>(() => _h.Connector.CallProcedureAsync(Call()))!;
            Assert.That(e.Kind, Is.EqualTo(PleasanterErrorKind.WriteResultUnknown));
            Assert.That(e.Message, Does.Contain("ClbConnectorTestEcho"));
            Assert.That(_h.Fake.Requests, Has.Count.EqualTo(1));
        }

        [Test]
        public void サーバーの障害でもやり直さない()
        {
            _h.Fake.Override(e => e.Path == "/api/extended/sql", _ => FakePleasanter.Error(HttpStatusCode.ServiceUnavailable, "busy"), 10);
            Assert.ThrowsAsync<PleasanterException>(() => _h.Connector.CallProcedureAsync(Call()));
            Assert.That(_h.Fake.Requests, Has.Count.EqualTo(1));
        }

        [Test]
        public void 名前が空ならエラーで送らない()
        {
            Assert.ThrowsAsync<PleasanterException>(() => _h.Connector.CallProcedureAsync(new ConnectorProcedureCall { Name = "  " }));
            Assert.That(_h.Fake.Requests, Is.Empty);
        }
    }
}

using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Harness;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test
{
    /// <summary>
    /// 「つながる前の失敗なら何も送られていない」と言い切れる前提を、本物のソケットで固定する:
    /// 本文のある要求は、送った後に接続を切られても、製品の既定の送信 (SocketsHttpHandler) が自動で送り直さない。
    /// 送り直すと、2 回目の接続の失敗 (ConnectionError) が「何も送られていない」と報告され、実は処理されたかもしれない書き込みを見誤る。
    /// 小さな HTTP サーバー (TcpListener) が、keep-alive の同じ接続の 1 回目の要求 (読み出し) には応答し、次の要求は全部読んでから
    /// 応答を返さずに待ち受けを止めて接続を切る。
    /// </summary>
    [NonParallelizable]
    public class WriteNotRetriedTest
    {
        /// <summary>1 回目の要求には応答し、2 回目以降の要求は読んでから待ち受けを止めて切る HTTP/1.1 のサーバー。</summary>
        sealed class CuttingServer : IAsyncDisposable
        {
            readonly TcpListener _listener = new(IPAddress.Loopback, 0);
            readonly CancellationTokenSource _stop = new();
            readonly Task _accepting;
            readonly object _lock = new();

            public int Port { get; }
            /// <summary>受け取った要求 (要求行)。</summary>
            public List<string> Requests { get; } = new();
            /// <summary>受け付けた接続の数。</summary>
            public int Connections;
            /// <summary>要求を受け取った接続の番号 (1 から)。</summary>
            public List<int> RequestConnections { get; } = new();
            /// <summary>切った要求を受け取り終えた。</summary>
            public TaskCompletionSource Cut { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public CuttingServer()
            {
                _listener.Start();
                Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _accepting = AcceptAsync();
            }

            async Task AcceptAsync()
            {
                var handlers = new List<Task>();
                try
                {
                    while (!_stop.IsCancellationRequested)
                    {
                        var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                        var number = Interlocked.Increment(ref Connections);
                        handlers.Add(HandleAsync(client, number));
                    }
                }
                catch (Exception e) when (e is OperationCanceledException || e is SocketException || e is ObjectDisposedException)
                {
                }
                await Task.WhenAll(handlers);
            }

            async Task HandleAsync(TcpClient client, int number)
            {
                using (client)
                {
                    var stream = client.GetStream();
                    var buffer = new List<byte>();
                    var chunk = new byte[8192];
                    try
                    {
                        while (true)
                        {
                            //要求の頭 (空行まで) と本文 (Content-Length) を全部読む
                            int headerEnd;
                            while ((headerEnd = IndexOfHeaderEnd(buffer)) < 0)
                            {
                                var read = await stream.ReadAsync(chunk, _stop.Token);
                                if (read == 0) return;
                                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
                            }
                            var head = Encoding.ASCII.GetString(buffer.GetRange(0, headerEnd).ToArray());
                            var length = 0;
                            foreach (var line in head.Split("\r\n"))
                            {
                                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                    length = int.Parse(line["Content-Length:".Length..].Trim(), CultureInfo.InvariantCulture);
                            }
                            while (buffer.Count < headerEnd + 4 + length)
                            {
                                var read = await stream.ReadAsync(chunk, _stop.Token);
                                if (read == 0) return;
                                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
                            }
                            buffer.RemoveRange(0, headerEnd + 4 + length);

                            bool first;
                            lock (_lock)
                            {
                                Requests.Add(head.Split("\r\n")[0]);
                                RequestConnections.Add(number);
                                first = Requests.Count == 1;
                            }
                            if (!first)
                            {
                                //応答を返さずに、待ち受けを止めてから切る (送り直しが来ても新しい接続は張れない)
                                _listener.Stop();
                                client.Client.Shutdown(SocketShutdown.Both);
                                client.Close();
                                Cut.TrySetResult();
                                return;
                            }
                            var body = Encoding.UTF8.GetBytes(new JsonObject
                            {
                                ["StatusCode"] = 200,
                                ["Response"] = new JsonObject { ["Offset"] = 0, ["PageSize"] = 200, ["TotalCount"] = 0, ["Data"] = new JsonArray() },
                            }.ToJsonString());
                            var response = Encoding.ASCII.GetBytes(
                                "HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " +
                                body.Length.ToString(CultureInfo.InvariantCulture) + "\r\nConnection: keep-alive\r\n\r\n");
                            await stream.WriteAsync(response, _stop.Token);
                            await stream.WriteAsync(body, _stop.Token);
                            await stream.FlushAsync(_stop.Token);
                        }
                    }
                    catch (Exception e) when (e is OperationCanceledException || e is IOException || e is SocketException || e is ObjectDisposedException)
                    {
                    }
                }
            }

            static int IndexOfHeaderEnd(List<byte> buffer)
            {
                for (var i = 0; i + 3 < buffer.Count; i++)
                {
                    if (buffer[i] == '\r' && buffer[i + 1] == '\n' && buffer[i + 2] == '\r' && buffer[i + 3] == '\n') return i;
                }
                return -1;
            }

            public async ValueTask DisposeAsync()
            {
                _stop.Cancel();
                _listener.Stop();
                await _accepting;
                _stop.Dispose();
            }
        }

        static readonly PleasanterTableDefinition Customers = new() { Name = "Customers", SiteId = FakeHarness.CustomersId };

        [TestCase("create")]
        [TestCase("update")]
        [TestCase("delete")]
        public async Task 送った後に切られた書き込みは送り直さず結果不明(string action)
        {
            await using var server = new CuttingServer();
            var delays = new List<TimeSpan>();
            //製品の既定の送信 (テスト用のハンドラを渡さない)
            var connection = new PleasanterConnection(FakeHarness.CreateSettings(e =>
            {
                e.Url = "http://127.0.0.1:" + server.Port.ToString(CultureInfo.InvariantCulture) + "/";
                e.TimeoutSeconds = 30;
            }))
            {
                Delay = e =>
                {
                    delays.Add(e);
                    return Task.CompletedTask;
                },
            };

            //1 回目: 読み出しに応答させて、接続を keep-alive で残す
            (await connection.SendAsync(connection.Settings.Url + "api/items/11/get", new JsonObject(), true)).Dispose();

            //2 回目: 同じ接続で送った書き込みは、全部読まれたあと応答なしで切られる
            Task write() => action switch
            {
                "create" => connection.CreateAsync(Customers, new JsonObject { ["Title"] = "x" }),
                "update" => connection.UpdateAsync(1, new JsonObject { ["Title"] = "x" }),
                _ => connection.DeleteAsync(1),
            };
            var e = Assert.ThrowsAsync<PleasanterException>(write)!;
            await server.Cut.Task.WaitAsync(TimeSpan.FromSeconds(10));

            //観測したことを出力に残す (.NET の分類)
            var inner = e.InnerException;
            TestContext.Out.WriteLine($"Kind={e.Kind} Message={e.Message}");
            TestContext.Out.WriteLine($"Inner={inner?.GetType().FullName} HttpRequestError={(inner as HttpRequestException)?.HttpRequestError} InnerInner={inner?.InnerException?.GetType().FullName}: {inner?.InnerException?.Message}");
            TestContext.Out.WriteLine($"Connections={server.Connections} Requests=[{string.Join(", ", server.Requests)}] RequestConnections=[{string.Join(", ", server.RequestConnections)}]");

            //送り直していない: サーバーが受け取った書き込みは 1 件 (読み出しと合わせて 2 件)・2 つとも同じ接続
            Assert.That(server.Requests, Has.Count.EqualTo(2));
            Assert.That(server.RequestConnections, Is.EqualTo(new[] { 1, 1 }));
            //「何も送られていない」と言わない
            Assert.That(e.Kind, Is.EqualTo(PleasanterErrorKind.WriteResultUnknown));
            Assert.That(e.Message, Does.Not.Contain("nothing was sent"));
            //.NET は「応答が途中で終わった」(ResponseEnded) に分類する (つながる前の失敗の分類ではない)
            Assert.That(inner, Is.InstanceOf<HttpRequestException>());
            Assert.That(((HttpRequestException)inner!).HttpRequestError, Is.EqualTo(HttpRequestError.ResponseEnded));
            Assert.That(delays, Is.Empty);
        }
    }
}

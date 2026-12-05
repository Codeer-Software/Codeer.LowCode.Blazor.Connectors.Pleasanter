using System.Net;
using System.Net.Sockets;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.DesignerTest.Harness
{
    /// <summary>
    /// 接続文字列の Url に書く 127.0.0.1 の空きポートで接続を受けてすぐ切る (応答しない)。接続が来たかを数える
    /// (デザイナがプリザンターに取りに行かないことの確認)。
    /// </summary>
    public sealed class ConnectionCounter : IDisposable
    {
        readonly TcpListener _listener;
        readonly CancellationTokenSource _cancel = new();
        int _connectionCount;

        public int ConnectionCount => Volatile.Read(ref _connectionCount);
        public string Url { get; }

        public ConnectionCounter()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
            _ = Task.Run(async () =>
            {
                while (!_cancel.IsCancellationRequested)
                {
                    try
                    {
                        using var client = await _listener.AcceptTcpClientAsync(_cancel.Token);
                        Interlocked.Increment(ref _connectionCount);
                    }
                    catch
                    {
                        if (_cancel.IsCancellationRequested) return;
                    }
                }
            });
        }

        public void Dispose()
        {
            _cancel.Cancel();
            _listener.Stop();
        }
    }
}

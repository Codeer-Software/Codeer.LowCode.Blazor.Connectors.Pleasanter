using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Harness;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test
{
    /// <summary>
    /// 接続文字列の CertificateThumbprint (自己署名の証明書のプリザンター向け) の TLS の動き。
    /// テストの中で自己署名の証明書を作り、プリザンターの応答を真似る https の Kestrel (実ソケット) を立てて、製品の既定の送信 (テスト用のハンドラを渡さない) でつなぐ。
    /// OS の信頼ストアは変えない (作った証明書は OS の検証に通らない)。
    /// </summary>
    [NonParallelizable]
    public class CertificateThumbprintTest
    {
        const string TlsFailedMessage = "Could not establish a TLS connection to Pleasanter, so nothing was sent. Usually the server certificate is not trusted: install a certificate trusted by this machine on the Pleasanter server, or set CertificateThumbprint in the connection string to the thumbprint of its certificate.";

        X509Certificate2 _certificate = null!;
        X509Certificate2 _other = null!;
        WebApplication _app = null!;
        string _url = string.Empty;
        int _requests;
        readonly List<TimeSpan> _delays = new();

        static X509Certificate2 CreateSelfSigned(string subject)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest($"CN={subject}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder();
            san.AddDnsName("localhost");
            san.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(san.Build());
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
            using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
            //Windows の SslStream は一時的な鍵の証明書を使えないので、PFX にして読み直す
            return new X509Certificate2(created.Export(X509ContentType.Pfx), (string?)null, X509KeyStorageFlags.Exportable);
        }

        //プリザンターの応答の形だけを返す (一覧は 0 行・更新は成功・拡張 SQL は本人 1 行)
        static async Task RespondAsync(HttpContext context)
        {
            var path = context.Request.Path.Value ?? string.Empty;
            JsonObject body;
            if (path.EndsWith("/api/extended/sql", StringComparison.Ordinal))
            {
                var row = new JsonObject { ["TenantId"] = 1, ["UserId"] = 5, ["LoginId"] = "taro", ["Name"] = "Taro" };
                body = new JsonObject { ["StatusCode"] = 200, ["Response"] = new JsonObject { ["Data"] = new JsonObject { ["Table"] = new JsonArray(row) } } };
            }
            else if (path.EndsWith("/get", StringComparison.Ordinal))
            {
                body = new JsonObject { ["StatusCode"] = 200, ["Response"] = new JsonObject { ["Offset"] = 0, ["PageSize"] = 200, ["TotalCount"] = 0, ["Data"] = new JsonArray() } };
            }
            else
            {
                body = new JsonObject { ["Id"] = 1, ["StatusCode"] = 200, ["Message"] = "ok" };
            }
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(body.ToJsonString());
        }

        [OneTimeSetUp]
        public async Task Start()
        {
            _certificate = CreateSelfSigned("CLB Pleasanter Test Self Signed");
            _other = CreateSelfSigned("CLB Pleasanter Test Other");

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(_certificate)));
            _app = builder.Build();
            //TLS を通った要求だけが数えられる (証明書で止まった接続は 1 つも届かない = API キーは送られていない)
            _app.Run(async context =>
            {
                Interlocked.Increment(ref _requests);
                await RespondAsync(context);
            });
            await _app.StartAsync();
            var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            _url = "https://127.0.0.1:" + new Uri(address).Port + "/pleasanter/";
        }

        [OneTimeTearDown]
        public async Task Stop()
        {
            if (_app != null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }
            _certificate?.Dispose();
            _other?.Dispose();
        }

        [SetUp]
        public void ResetCount()
        {
            Interlocked.Exchange(ref _requests, 0);
            _delays.Clear();
        }

        //製品の既定の送信 (CertificateThumbprint を見るもの) の接続。読み出しのやり直しは待たずに記録する
        PleasanterConnection Connect(string thumbprint)
        {
            var settings = FakeHarness.CreateSettings(e =>
            {
                e.Url = _url;
                e.TimeoutSeconds = 30;
                e.CertificateThumbprint = thumbprint;
            });
            return new PleasanterConnection(settings)
            {
                Delay = e =>
                {
                    _delays.Add(e);
                    return Task.CompletedTask;
                },
            };
        }

        string ReadUrl => _url + "api/items/11/get";

        static async Task ReadAsync(PleasanterConnection connection, string url) => (await connection.SendAsync(url, new JsonObject(), true)).Dispose();

        static string Sha256Of(X509Certificate2 certificate) => certificate.GetCertHashString(HashAlgorithmName.SHA256);
        static string Sha1Of(X509Certificate2 certificate) => certificate.GetCertHashString(HashAlgorithmName.SHA1);

        static string WithColons(string hex) => string.Join(":", Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2))).ToLowerInvariant();

        static string ChangeOneDigit(string hex) => (hex[0] == '0' ? '1' : '0') + hex[1..];

        void AssertCertificateRejected(PleasanterException e)
        {
            Assert.That(e.Kind, Is.EqualTo(PleasanterErrorKind.ServiceUnavailable));
            Assert.That(e.Message, Is.EqualTo(TlsFailedMessage));
            //原因は TLS の証明書の検証 (InnerException にだけ残る)
            Assert.That(e.InnerException, Is.InstanceOf<HttpRequestException>());
            Assert.That(e.InnerException!.InnerException, Is.InstanceOf<AuthenticationException>());
            //送り直さない (やり直しの待ちが無い)・何も届いていない
            Assert.That(_delays, Is.Empty);
            Assert.That(_requests, Is.EqualTo(0));
        }

        [Test]
        public void 拇印なしでは自己署名の証明書につながらない()
        {
            var e = Assert.ThrowsAsync<PleasanterException>(() => ReadAsync(Connect(string.Empty), ReadUrl))!;
            AssertCertificateRejected(e);
            //メッセージにホスト名を入れない
            Assert.That(e.Message, Does.Not.Contain("127.0.0.1"));
        }

        [Test]
        public void 拇印なしの書き込みは結果不明でなく何も送られていないエラー()
        {
            var e = Assert.ThrowsAsync<PleasanterException>(() => Connect(string.Empty).UpdateAsync(1, new JsonObject()))!;
            AssertCertificateRejected(e);
        }

        [Test]
        public async Task 正しいSHA256の拇印ならつながる()
        {
            await ReadAsync(Connect(Sha256Of(_certificate)), ReadUrl);
            Assert.That(_requests, Is.EqualTo(1));
        }

        [Test]
        public async Task 正しいSHA1の拇印ならつながる()
        {
            await ReadAsync(Connect(Sha1Of(_certificate)), ReadUrl);
            Assert.That(_requests, Is.EqualTo(1));
        }

        [Test]
        public async Task コロン区切りの小文字の拇印でもつながる()
        {
            await ReadAsync(Connect(WithColons(Sha256Of(_certificate))), ReadUrl);
            Assert.That(_requests, Is.EqualTo(1));
        }

        [Test]
        public async Task 正しい拇印なら書き込みもできる()
        {
            await Connect(Sha256Of(_certificate)).UpdateAsync(1, new JsonObject());
            Assert.That(_requests, Is.EqualTo(1));
        }

        [Test]
        public void 一文字違う拇印ではつながらない()
        {
            var sha256 = Assert.ThrowsAsync<PleasanterException>(() => ReadAsync(Connect(ChangeOneDigit(Sha256Of(_certificate))), ReadUrl))!;
            AssertCertificateRejected(sha256);
            var sha1 = Assert.ThrowsAsync<PleasanterException>(() => ReadAsync(Connect(ChangeOneDigit(Sha1Of(_certificate))), ReadUrl))!;
            AssertCertificateRejected(sha1);
        }

        [Test]
        public void 別の証明書の拇印ではつながらない()
        {
            var e = Assert.ThrowsAsync<PleasanterException>(() => ReadAsync(Connect(Sha256Of(_other)), ReadUrl))!;
            AssertCertificateRejected(e);
        }

        // ---------------------------------------------------------------- ブラウザのセッションの確認 (別の HttpClient) も同じ

        static readonly KeyValuePair<string, string>[] SessionCookies = { new(".AspNetCore.Cookies", "auth-value") };

        const string SessionTlsFailedMessage = "Could not establish a TLS connection to Pleasanter. Usually the server certificate is not trusted: install a certificate trusted by this machine on the Pleasanter server, or set CertificateThumbprint in the connection string.";

        [Test]
        public async Task セッションの確認_拇印なしでは失敗しCookieは送られない()
        {
            var result = await Connect(string.Empty).VerifySessionAsync(SessionCookies);
            Assert.That(result.Status, Is.EqualTo(PleasanterSessionStatus.Failed));
            //型名だけでなく、連携用の接続と同じく拇印を案内する (ホスト名は入れない)
            Assert.That(result.Message, Is.EqualTo(SessionTlsFailedMessage));
            Assert.That(result.Message, Does.Not.Contain("127.0.0.1"));
            Assert.That(_requests, Is.EqualTo(0));
        }

        [TestCase("SHA256")]
        [TestCase("SHA1")]
        public async Task セッションの確認_正しい拇印なら通る(string algorithm)
        {
            var thumbprint = algorithm == "SHA256" ? Sha256Of(_certificate) : Sha1Of(_certificate);
            var result = await Connect(thumbprint).VerifySessionAsync(SessionCookies);
            Assert.That(result.Status, Is.EqualTo(PleasanterSessionStatus.Authenticated), result.Message);
            Assert.That(result.Identity!.UserId, Is.EqualTo(5));
        }

        [Test]
        public async Task セッションの確認_違う拇印では失敗しCookieは送られない()
        {
            var result = await Connect(ChangeOneDigit(Sha256Of(_certificate))).VerifySessionAsync(SessionCookies);
            Assert.That(result.Status, Is.EqualTo(PleasanterSessionStatus.Failed));
            //型名だけでなく、連携用の接続と同じく拇印を案内する (ホスト名は入れない)
            Assert.That(result.Message, Is.EqualTo(SessionTlsFailedMessage));
            Assert.That(result.Message, Does.Not.Contain("127.0.0.1"));
            Assert.That(_requests, Is.EqualTo(0));
        }
    }
}

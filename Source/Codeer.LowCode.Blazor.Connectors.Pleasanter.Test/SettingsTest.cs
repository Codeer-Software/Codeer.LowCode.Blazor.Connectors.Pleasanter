using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Harness;
using Codeer.LowCode.Blazor.SystemSettings;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test
{
    /// <summary>接続文字列の読み方と設定の検査。</summary>
    public class SettingsTest
    {
        static DataSource Source(string connectionString) => new() { Name = "PL", ConnectionString = connectionString };

        [Test]
        public void 接続文字列を読む()
        {
            var settings = PleasanterConnectionSettings.FromDataSource(Source(
                "Provider=Pleasanter;Url=https://example.com/pleasanter;ApiKey=k;Sites=Projects:1200, Customers:1300;MaxRows=50;TimeoutSeconds=7;EmptyDate=1900-01-01"))!;

            Assert.That(settings.Name, Is.EqualTo("PL"));
            Assert.That(settings.Url, Is.EqualTo("https://example.com/pleasanter/"));
            Assert.That(settings.ApiKey, Is.EqualTo("k"));
            Assert.That(settings.Sites, Is.EqualTo(new Dictionary<string, long> { ["Projects"] = 1200, ["Customers"] = 1300 }));
            Assert.That((settings.MaxRows, settings.TimeoutSeconds), Is.EqualTo((50, 7)));
            Assert.That(settings.EmptyDate, Is.EqualTo(new DateTime(1900, 1, 1)));
        }

        [Test]
        public void 既定値()
        {
            var settings = PleasanterConnectionSettings.FromDataSource(Source("Provider=pleasanter;Url=https://example.com/;ApiKey=k;Sites=A:1"))!;
            Assert.That((settings.MaxRows, settings.TimeoutSeconds), Is.EqualTo((10000, 100)));
            Assert.That(settings.EmptyDate, Is.EqualTo(new DateTime(1899, 12, 30)));
        }

        [TestCase("Server=x;Database=y")]
        [TestCase("Provider=FileMaker;Url=https://example.com/")]
        [TestCase("not a connection string ===")]
        public void プリザンター用でなければnull(string connectionString)
            => Assert.That(PleasanterConnectionSettings.FromDataSource(Source(connectionString)), Is.Null);

        [TestCase("Sites=A")]
        [TestCase("Sites=A:0")]
        [TestCase("Sites=A:-1")]
        [TestCase("Sites=A-B:1")]
        [TestCase("Sites=A:1,A:2")]
        [TestCase("Sites=A:1,B:1")]
        [TestCase("Sites=A:1;MaxRows=0")]
        [TestCase("Sites=A:1;TimeoutSeconds=x")]
        [TestCase("Sites=A:1;EmptyDate=1900/01/01")]
        public void 書き方の誤りは黙って既定値にしない(string part)
            => Assert.Throws<PleasanterException>(() => PleasanterConnectionSettings.FromDataSource(Source("Provider=Pleasanter;Url=https://example.com/;ApiKey=k;" + part)));

        [TestCase("http://example.com/")]
        [TestCase("ftp://example.com/")]
        [TestCase("https://example.com/?a=1")]
        [TestCase("https://user@example.com/")]
        [TestCase("")]
        public void URLはhttpsだけ(string url)
        {
            var settings = new PleasanterConnectionSettings { Name = "PL", Url = url, ApiKey = "k" };
            Assert.Throws<PleasanterException>(() => new PleasanterConnection(settings));
        }

        [TestCase("http://localhost:59803/")]
        [TestCase("http://127.0.0.1/pleasanter/")]
        [TestCase("https://example.com/pleasanter/")]
        public void このマシン自身ならhttpを許す(string url)
            => Assert.DoesNotThrow(() => new PleasanterConnection(new PleasanterConnectionSettings { Name = "PL", Url = url, ApiKey = "k" }));

        [Test]
        public void APIキーは必須()
            => Assert.Throws<PleasanterException>(() => new PleasanterConnection(new PleasanterConnectionSettings { Name = "PL", Url = "https://example.com/" }));

        [Test]
        public void 設定の誤りのメッセージにAPIキーを出さない()
        {
            var e = Assert.Throws<PleasanterException>(() => PleasanterConnectionSettings.FromDataSource(Source("Provider=Pleasanter;Url=https://example.com/;ApiKey=secret-key-123;Sites=A:x")))!;
            Assert.That(e.Message, Does.Not.Contain("secret-key-123"));
        }

        [Test]
        public void FromDataSourcesはプリザンター用だけを同じ設定なら同じ接続で返す()
        {
            var sources = new[]
            {
                Source("Provider=Pleasanter;Url=https://example.com/;ApiKey=k;Sites=A:1"),
                new DataSource { Name = "Main", ConnectionString = "Server=x;Database=y" },
            };
            var first = PleasanterConnection.FromDataSources(sources);
            var second = PleasanterConnection.FromDataSources(sources);
            Assert.That(first, Has.Count.EqualTo(1));
            Assert.That(second.Single(), Is.SameAs(first.Single()));

            var otherKey = PleasanterConnection.FromDataSources(new[] { Source("Provider=Pleasanter;Url=https://example.com/;ApiKey=k2;Sites=A:1") });
            Assert.That(otherKey.Single(), Is.Not.SameAs(first.Single()));
        }

        // ---------------------------------------------------------------- Sites の誤りの文言

        [TestCase("Customers", "'Customers'")]
        [TestCase("A:x", "'A:x'")]
        [TestCase("A:0", "'A:0'")]
        [TestCase("Customers:1300, Orders", "'Orders'")]
        public void Sitesの普通の誤りは誤っている部分を文言に出す(string sites, string shown)
        {
            var e = Assert.Throws<PleasanterException>(() => PleasanterConnectionSettings.FromDataSource(Source("Provider=Pleasanter;Url=https://example.com/;ApiKey=k;Sites=" + sites)))!;
            Assert.That(e.Message, Does.Contain(shown + " in Sites is invalid."));
        }

        //接続文字列の区切りを誤ると、ほかの項目の値が Sites に紛れ込む
        [TestCase("Customers:1300,ApiKey=secret-key-123")]
        [TestCase("Customers:1300,ApiKey=SECRETKEY123")]
        [TestCase("Customers:1300,0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")] //128 桁の 16 進 (API キーの形)
        [TestCase("Customers:1300,パスワード:1")]
        public void Sitesに紛れ込んだほかの値は文言に出さない(string sites)
        {
            //値に = を含むものは ' で囲む (接続文字列の書き方として正しくする)
            var e = Assert.Throws<PleasanterException>(() => PleasanterConnectionSettings.FromDataSource(Source($"Provider=Pleasanter;Url=https://example.com/;ApiKey=k;Sites='{sites}'")))!;
            var stray = sites.Split(',')[1];
            Assert.That(e.Message, Does.Contain("an entry in Sites is invalid."));
            Assert.That(e.Message, Does.Not.Contain(stray));
            Assert.That(e.Message, Does.Not.Contain("SECRET").And.Not.Contain("secret"));
        }

        [Test]
        public void 設定から作ったSitesの誤りも同じ規則で文言に出す()
        {
            var shown = Assert.Throws<PleasanterException>(() => FakeHarness.CreateSettings(e => e.Sites = new() { ["A-B"] = 1 }).Validate())!;
            Assert.That(shown.Message, Does.Contain("an entry in Sites is invalid."));
            var plain = Assert.Throws<PleasanterException>(() => FakeHarness.CreateSettings(e => e.Sites = new() { ["A"] = 0 }).Validate())!;
            Assert.That(plain.Message, Does.Contain("'A:0' in Sites is invalid."));
        }

        // ---------------------------------------------------------------- TimeoutSeconds の上限

        [Test]
        public void TimeoutSecondsはHttpClientに設定できる上限まで()
        {
            var max = int.MaxValue / 1000;
            Assert.DoesNotThrow(() => new PleasanterConnection(FakeHarness.CreateSettings(e => e.TimeoutSeconds = max)));
            var settings = FakeHarness.CreateSettings(e => e.TimeoutSeconds = max + 1);
            var e = Assert.Throws<PleasanterException>(() => settings.Validate())!;
            Assert.That(e.Message, Does.Contain($"TimeoutSeconds must be {max} or less."));
            //接続を作るときも ArgumentOutOfRangeException でなく PleasanterException
            Assert.Throws<PleasanterException>(() => new PleasanterConnection(settings));
        }

        [Test]
        public void 接続文字列の大きすぎるTimeoutSecondsもFromDataSourcesでPleasanterException()
        {
            var source = Source($"Provider=Pleasanter;Url=https://example.com/;ApiKey=timeout-{Guid.NewGuid():N};Sites=A:1;TimeoutSeconds={int.MaxValue}");
            Assert.That(PleasanterConnectionSettings.FromDataSource(source)!.TimeoutSeconds, Is.EqualTo(int.MaxValue));
            var e = Assert.Throws<PleasanterException>(() => PleasanterConnection.FromDataSources(new[] { source }))!;
            Assert.That(e.Message, Does.Contain("TimeoutSeconds must be"));
        }

        // ---------------------------------------------------------------- 証明書の拇印 (CertificateThumbprint)

        const string Sha1 = "A1B2C3D4E5F60718293A4B5C6D7E8F9012345678";
        const string Sha256 = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";

        [Test]
        public void 拇印を接続文字列から読む()
        {
            var settings = PleasanterConnectionSettings.FromDataSource(Source($"Provider=Pleasanter;Url=https://example.com/;ApiKey=k;Sites=A:1;CertificateThumbprint={Sha1}"))!;
            Assert.That(settings.CertificateThumbprint, Is.EqualTo(Sha1));
            Assert.DoesNotThrow(() => settings.Validate());
        }

        [Test]
        public void 拇印を省略すると空()
        {
            var settings = PleasanterConnectionSettings.FromDataSource(Source("Provider=Pleasanter;Url=https://example.com/;ApiKey=k;Sites=A:1"))!;
            Assert.That(settings.CertificateThumbprint, Is.Empty);
            Assert.DoesNotThrow(() => settings.Validate());
        }

        [Test]
        public void コロン区切りと空白を含む拇印も接続文字列から読める()
        {
            //: と空白を含む値は ' で囲まなくても読める (; と = が無いので)
            var settings = PleasanterConnectionSettings.FromDataSource(Source(
                "Provider=Pleasanter;Url=https://example.com/;ApiKey=k;Sites=A:1;CertificateThumbprint=a1:b2:c3:d4 e5:f6:07:18:29:3a:4b:5c:6d:7e:8f:90:12:34:56:78"))!;
            Assert.That(settings.CertificateThumbprint, Is.EqualTo("a1:b2:c3:d4 e5:f6:07:18:29:3a:4b:5c:6d:7e:8f:90:12:34:56:78"));
            Assert.DoesNotThrow(() => settings.Validate());
        }

        [TestCase(Sha1)]
        [TestCase(Sha256)]
        [TestCase("a1b2c3d4e5f60718293a4b5c6d7e8f9012345678")]
        [TestCase("A1:B2:C3:D4:E5:F6:07:18:29:3A:4B:5C:6D:7E:8F:90:12:34:56:78")]
        [TestCase("A1 B2 C3 D4 E5 F6 07 18 29 3A 4B 5C 6D 7E 8F 90 12 34 56 78")]
        [TestCase(" A1B2C3D4E5F60718293A4B5C6D7E8F9012345678 ")]
        [TestCase("")]
        [TestCase("   ")]
        public void 正しい拇印と空は通る(string thumbprint)
            => Assert.DoesNotThrow(() => FakeHarness.CreateSettings(e => e.CertificateThumbprint = thumbprint).Validate());

        [TestCase("A1B2C3D4E5F60718293A4B5C6D7E8F901234567")]           //39 桁
        [TestCase("A1B2C3D4E5F60718293A4B5C6D7E8F90123456780")]         //41 桁
        [TestCase("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDE")] //63 桁
        [TestCase("A1B2C3D4E5F60718293A4B5C6D7E8F901234567G")]           //16 進でない文字 (40 桁)
        [TestCase("A1B2C3D4-E5F60718293A4B5C6D7E8F9012345678")]          //: と空白のほかの区切り
        [TestCase(":::")]
        public void 拇印の桁数と文字が正しくなければエラー(string thumbprint)
        {
            var settings = FakeHarness.CreateSettings(e => e.CertificateThumbprint = thumbprint);
            var e = Assert.Throws<PleasanterException>(() => settings.Validate())!;
            Assert.That(e.Message, Does.Contain("CertificateThumbprint"));
            Assert.That(e.Message, Does.Contain("SHA-256 (64 hex digits) or SHA-1 (40 hex digits)"));
            //接続も作らない
            Assert.Throws<PleasanterException>(() => new PleasanterConnection(settings));
        }

        [Test]
        public void 拇印が違えば別の接続()
        {
            var a = FakeHarness.CreateSettings(e => e.CertificateThumbprint = Sha1);
            var b = FakeHarness.CreateSettings(e => e.CertificateThumbprint = "A1B2C3D4E5F60718293A4B5C6D7E8F9012345679");
            var none = FakeHarness.CreateSettings();
            Assert.That(a.GetIdentityKey(), Is.Not.EqualTo(b.GetIdentityKey()));
            Assert.That(a.GetIdentityKey(), Is.Not.EqualTo(none.GetIdentityKey()));
        }

        [TestCase("a1b2c3d4e5f60718293a4b5c6d7e8f9012345678")]
        [TestCase("A1:B2:C3:D4:E5:F6:07:18:29:3A:4B:5C:6D:7E:8F:90:12:34:56:78")]
        [TestCase("a1 b2 c3 d4 e5 f6 07 18 29 3a 4b 5c 6d 7e 8f 90 12 34 56 78")]
        public void 書き方が違っても同じ拇印なら同じ接続(string thumbprint)
        {
            var a = FakeHarness.CreateSettings(e => e.CertificateThumbprint = Sha1);
            var b = FakeHarness.CreateSettings(e => e.CertificateThumbprint = thumbprint);
            Assert.That(b.GetIdentityKey(), Is.EqualTo(a.GetIdentityKey()));
        }

        //接続は static に共有されるので、ほかのテストと重ならない API キーにする
        static DataSource ThumbprintSource(string apiKey, string? thumbprint)
            => Source($"Provider=Pleasanter;Url=https://example.com/;ApiKey={apiKey};Sites=A:1" + (thumbprint == null ? string.Empty : $";CertificateThumbprint='{thumbprint}'"));

        [Test]
        public void FromDataSourcesは拇印が違えば別の接続を返し同じ拇印なら同じ接続を返す()
        {
            var apiKey = "cert-" + Guid.NewGuid().ToString("N");
            var connections = PleasanterConnection.FromDataSources(new[]
            {
                ThumbprintSource(apiKey, Sha1),
                ThumbprintSource(apiKey, "a1:b2:c3:d4:e5:f6:07:18:29:3a:4b:5c:6d:7e:8f:90:12:34:56:78"),
                ThumbprintSource(apiKey, Sha256),
            });
            Assert.That(connections, Has.Count.EqualTo(3));
            Assert.That(connections[1], Is.SameAs(connections[0]));
            Assert.That(connections[2], Is.Not.SameAs(connections[0]));
        }

        [TestCase("XYZ")]
        [TestCase(":::")]
        [TestCase("A1B2C3D4E5F60718293A4B5C6D7E8F901234567G")]
        public void FromDataSourcesは誤った拇印を既存の正しい接続に相乗りさせずエラーにする(string thumbprint)
        {
            //誤った拇印は正規化すると空になり、拇印なしと同じキーになる書き方がある。先に拇印なしの接続を作っておく
            var apiKey = "cert-" + Guid.NewGuid().ToString("N");
            var existing = PleasanterConnection.FromDataSources(new[] { ThumbprintSource(apiKey, null) });
            Assert.That(existing, Has.Count.EqualTo(1));
            var e = Assert.Throws<PleasanterException>(() => PleasanterConnection.FromDataSources(new[] { ThumbprintSource(apiKey, thumbprint) }))!;
            Assert.That(e.Message, Does.Contain("CertificateThumbprint"));
        }

        [Test]
        public void 既定のCookieの名前()
            => Assert.That(PleasanterConnection.DefaultSessionCookiePrefixes, Is.EqualTo(new[] { ".AspNetCore.Cookies", "Pleasanter_SessionGuid", ".AspNetCore.Session" }));
    }
}

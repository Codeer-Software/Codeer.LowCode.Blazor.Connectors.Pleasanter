using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Test.Harness;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Test
{
    /// <summary>ログイン ID とパスワードの確認 (VerifyCredentialsAsync) を偽物のプリザンターで確かめる。</summary>
    public class CredentialTest
    {
        const string LoginId = "taro@example.invalid";
        const string Password = "Fake-Passw0rd-Secret";
        const string Code = "987654";

        //認めたときの応答 (画面への指示の並び。移動 (Href) が入る)
        const string Accepted = "[{\"Method\":\"Message\",\"Value\":\"{\\\"Id\\\":\\\"LoggedIn\\\",\\\"Text\\\":\\\"ログインしました\\\",\\\"Css\\\":\\\"alert-success\\\"}\"},{\"Method\":\"Href\",\"Value\":\"/\"}]";

        //拡張 SQL が返す本人 (渡したログイン ID と違う値を返させて、写しでないことを確かめる)
        const string WhoAmI = "{\"StatusCode\":200,\"Response\":{\"Data\":{\"Table\":[{\"TenantId\":1,\"UserId\":5,\"LoginId\":\"resolved-taro\",\"Name\":\"太郎\"}]}}}";

        FakeHarness _h = null!;
        List<string> _methods = null!;
        PleasanterConnection _connection = null!;

        [SetUp]
        public void SetUp()
        {
            _h = new FakeHarness();
            //要求の HTTP メソッドを記録するため、偽物の手前に記録だけする口を挟んだ接続を使う
            _methods = new List<string>();
            _connection = new PleasanterConnection(FakeHarness.CreateSettings(), new MethodRecorder(_h.Fake, _methods));
        }

        sealed class MethodRecorder : DelegatingHandler
        {
            readonly List<string> _methods;

            public MethodRecorder(HttpMessageHandler inner, List<string> methods) : base(inner) => _methods = methods;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                lock (_methods) _methods.Add(request.Method.Method);
                return base.SendAsync(request, cancellationToken);
            }
        }

        static HttpResponseMessage Authenticate(string body, params string[] setCookies)
        {
            var response = FakePleasanter.Json(HttpStatusCode.OK, body);
            foreach (var cookie in setCookies) response.Headers.TryAddWithoutValidation("Set-Cookie", cookie);
            return response;
        }

        static readonly string[] SessionSetCookies =
        {
            ".AspNetCore.Cookies=auth-value; expires=Wed, 09 Dec 2026 00:00:00 GMT; path=/pleasanter; secure; samesite=lax; httponly",
            "Pleasanter_SessionGuid=guid-value; path=/pleasanter; httponly",
        };

        const string ForwardedCookie = ".AspNetCore.Cookies=auth-value; Pleasanter_SessionGuid=guid-value";

        void RespondAuthenticate(Func<HttpResponseMessage> response) => _h.Fake.Override(e => e.Path == "/users/authenticate", _ => response());
        void RespondWhoAmI(Func<HttpResponseMessage> response) => _h.Fake.Override(e => e.Path == "/api/extended/sql", _ => response());
        void RespondLogout(Func<HttpResponseMessage> response) => _h.Fake.Override(e => e.Path == "/users/logout", _ => response());

        void SetUpAccepted()
        {
            RespondAuthenticate(() => Authenticate(Accepted, SessionSetCookies));
            RespondWhoAmI(() => FakePleasanter.Json(HttpStatusCode.OK, WhoAmI));
            RespondLogout(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>", Encoding.UTF8, "text/html") });
        }

        static Dictionary<string, string> Form(RecordedRequest request)
        {
            var parsed = HttpUtility.ParseQueryString(request.Body);
            return parsed.AllKeys.Where(e => e != null).ToDictionary(e => e!, e => parsed[e]!);
        }

        static void AssertNoSecrets(PleasanterCredentialResult result)
        {
            Assert.That(result.Message, Does.Not.Contain(Password));
            Assert.That(result.Message, Does.Not.Contain(Code));
        }

        int AuthenticateCount => _h.Fake.Requests.Count(e => e.Path == "/users/authenticate");

        // ---------------------------------------------------------------- 認めたとき

        [Test]
        public async Task 認めたら発行されたセッションで本人を問い合わせてログアウトする()
        {
            SetUpAccepted();

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Authenticated), result.Message);
            Assert.That(result.IsAuthenticated, Is.True);
            Assert.That(result.Message, Is.Empty);
            Assert.That((result.Identity!.TenantId, result.Identity.UserId, result.Identity.LoginId, result.Identity.Name), Is.EqualTo((1, 5, "resolved-taro", "太郎")),
                "本人は拡張 SQL が返した値 (渡したログイン ID の写しではない)");

            var requests = _h.Fake.Requests;
            Assert.That(requests.Select(e => e.Path), Is.EqualTo(new[] { "/users/authenticate", "/api/extended/sql", "/users/logout" }), "要求は 3 つでこの順");
            Assert.That(_methods, Is.EqualTo(new[] { "POST", "POST", "GET" }));

            //ログインの口: フォームでログイン ID とパスワード。コードなしなら認証コードを送らない。API キーは送らない
            var authenticate = requests[0];
            Assert.That(authenticate.Url, Is.EqualTo(FakePleasanter.Url + "users/authenticate"));
            Assert.That(authenticate.Header("Content-Type"), Does.StartWith("application/x-www-form-urlencoded"));
            var form = Form(authenticate);
            Assert.That(form["Users_LoginId"], Is.EqualTo(LoginId));
            Assert.That(form["Users_Password"], Is.EqualTo(Password));
            Assert.That(form.ContainsKey("SecondaryAuthenticationCode"), Is.False);
            Assert.That(authenticate.Header("Cookie"), Is.Null);

            //本人の問い合わせ: 受け取った Cookie (名前と値だけ。属性は付けない)
            var whoAmI = requests[1];
            Assert.That(whoAmI.Url, Is.EqualTo(FakePleasanter.Url + "api/extended/sql"));
            Assert.That(whoAmI.Json["Name"]!.GetValue<string>(), Is.EqualTo(PleasanterConnection.DefaultWhoAmISqlName));
            Assert.That(whoAmI.Header("Cookie"), Is.EqualTo(ForwardedCookie));

            //ログアウト: 同じ Cookie
            var logout = requests[2];
            Assert.That(logout.Url, Is.EqualTo(FakePleasanter.Url + "users/logout"));
            Assert.That(logout.Header("Cookie"), Is.EqualTo(ForwardedCookie));

            foreach (var request in requests)
            {
                Assert.That(request.Body, Does.Not.Contain(FakePleasanter.ApiKey), "API キーは送らない: " + request.Path);
                Assert.That(request.Body, Does.Not.Contain("ApiKey"), request.Path);
                Assert.That(request.Headers.Values.Any(e => e.Contains(FakePleasanter.ApiKey)), Is.False, request.Path);
            }
        }

        [Test]
        public async Task 認証コードを渡したらフォームで送る()
        {
            SetUpAccepted();

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password, Code);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Authenticated), result.Message);
            var form = Form(_h.Fake.Requests[0]);
            Assert.That(form["Users_LoginId"], Is.EqualTo(LoginId));
            Assert.That(form["Users_Password"], Is.EqualTo(Password));
            Assert.That(form["SecondaryAuthenticationCode"], Is.EqualTo(Code));
        }

        [Test]
        public async Task 名前を指定した拡張SQL()
        {
            SetUpAccepted();

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password, null, "MyWhoAmI");

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Authenticated), result.Message);
            var whoAmI = _h.Fake.Requests.Single(e => e.Path == "/api/extended/sql");
            Assert.That(whoAmI.Json["Name"]!.GetValue<string>(), Is.EqualTo("MyWhoAmI"));
        }

        [Test]
        public async Task 値が空のSetCookieは転送しない()
        {
            RespondAuthenticate(() => Authenticate(Accepted,
                ".AspNetCore.Session=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/pleasanter",
                SessionSetCookies[0],
                ".AspNetCore.CookiesC1=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/pleasanter",
                SessionSetCookies[1]));
            RespondWhoAmI(() => FakePleasanter.Json(HttpStatusCode.OK, WhoAmI));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Authenticated), result.Message);
            Assert.That(_h.Fake.Requests.Single(e => e.Path == "/api/extended/sql").Header("Cookie"), Is.EqualTo(ForwardedCookie));
            Assert.That(_h.Fake.Requests.Single(e => e.Path == "/users/logout").Header("Cookie"), Is.EqualTo(ForwardedCookie));
        }

        // ---------------------------------------------------------------- 認証コードを求めたとき

        [Test]
        public async Task 認証コードを求めたらCodeRequired()
        {
            RespondAuthenticate(() => Authenticate(
                "[{\"Method\":\"Html\",\"Target\":\"#SecondaryAuthentications\",\"Value\":\"<div>code</div>\"},{\"Method\":\"Focus\",\"Target\":\"#SecondaryAuthenticationCode\"}]",
                SessionSetCookies));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.CodeRequired), result.Message);
            Assert.That(result.Identity, Is.Null);
            AssertNoSecrets(result);
            Assert.That(_h.Fake.Requests.Select(e => e.Path), Is.EqualTo(new[] { "/users/authenticate" }), "拡張 SQL・ログアウトを呼ばない");
        }

        //誤ったコードの応答 (コードの欄への移動だけ) を「コードを求めた」と読むと、呼ぶ側が失敗に数えなくなる
        [Test]
        public async Task 誤った認証コードの応答はCodeRequiredにしない()
        {
            var value = new JsonObject { ["Id"] = "SecondaryAuthentication", ["Text"] = "認証コードが正しくありません。", ["Css"] = "alert-error" }.ToJsonString();
            var body = new JsonArray(
                new JsonObject { ["Method"] = "Message", ["Target"] = "#LoginMessage", ["Value"] = value },
                new JsonObject { ["Method"] = "Focus", ["Target"] = "#SecondaryAuthenticationCode" }).ToJsonString();
            RespondAuthenticate(() => Authenticate(body));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password, Code);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Unauthenticated), result.Message);
            Assert.That(result.Message, Does.Contain("(SecondaryAuthentication)"));
            AssertNoSecrets(result);
        }

        [Test]
        public async Task 認めた応答でもCookieが無ければFailed()
        {
            RespondAuthenticate(() => Authenticate(Accepted));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Failed), result.Message);
            Assert.That(result.Identity, Is.Null);
            Assert.That(_h.Fake.Requests.Select(e => e.Path), Is.EqualTo(new[] { "/users/authenticate" }), "拡張 SQL を呼ばない");
        }

        // ---------------------------------------------------------------- 認めなかったとき

        static string MessageCommand(string id)
        {
            var value = new JsonObject { ["Id"] = id, ["Text"] = "ログインIDまたはパスワードが正しくありません。", ["Css"] = "alert-error" }.ToJsonString();
            return new JsonArray(new JsonObject { ["Method"] = "Message", ["Value"] = value }).ToJsonString();
        }

        [Test]
        public async Task 認めなかったらUnauthenticatedで理由の種類だけ入れる()
        {
            RespondAuthenticate(() => Authenticate(MessageCommand("Authentication")));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Unauthenticated), result.Message);
            Assert.That(result.Identity, Is.Null);
            Assert.That(result.Message, Does.Contain("Authentication"));
            Assert.That(result.Message, Does.Not.Contain("正しくありません"), "文言は入れない");
            AssertNoSecrets(result);
            Assert.That(_h.Fake.Requests.Select(e => e.Path), Is.EqualTo(new[] { "/users/authenticate" }));
        }

        [TestCase("Auth-Error!")]
        [TestCase("Auth\r\nInjected: x")]
        [TestCase("Auth;Id")]
        public async Task 英数字でないIdは入れない(string id)
        {
            RespondAuthenticate(() => Authenticate(MessageCommand(id)));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Unauthenticated), result.Message);
            Assert.That(result.Message, Does.Not.Contain("Auth"));
            Assert.That(result.Message, Does.Not.Contain("("));
            AssertNoSecrets(result);
        }

        // ---------------------------------------------------------------- 認めたが本人が決まらないとき

        static IEnumerable<TestCaseData> UnresolvedWhoAmI()
        {
            yield return new TestCaseData(HttpStatusCode.Unauthorized, "{}");
            yield return new TestCaseData(HttpStatusCode.OK, "{\"StatusCode\":200,\"Response\":{\"Data\":{\"Table\":[]}}}");
            yield return new TestCaseData(HttpStatusCode.OK, "{\"StatusCode\":200,\"Response\":{\"Data\":{\"Table\":[{\"TenantId\":1,\"UserId\":0}]}}}");
        }

        [TestCaseSource(nameof(UnresolvedWhoAmI))]
        public async Task 本人が決まらない(HttpStatusCode code, string body)
        {
            RespondAuthenticate(() => Authenticate(Accepted, SessionSetCookies));
            RespondWhoAmI(() => FakePleasanter.Json(code, body));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Failed), result.Message);
            Assert.That(result.Identity, Is.Null);
            AssertNoSecrets(result);
            Assert.That(_h.Fake.Requests.Select(e => e.Path), Is.EqualTo(new[] { "/users/authenticate", "/api/extended/sql", "/users/logout" }));
            Assert.That(_h.Fake.Requests[2].Header("Cookie"), Is.EqualTo(ForwardedCookie));
        }

        // ---------------------------------------------------------------- ログアウトの失敗

        [Test]
        public async Task ログアウトが500でも認証済み()
        {
            RespondAuthenticate(() => Authenticate(Accepted, SessionSetCookies));
            RespondWhoAmI(() => FakePleasanter.Json(HttpStatusCode.OK, WhoAmI));
            RespondLogout(() => FakePleasanter.Error(HttpStatusCode.InternalServerError, "error"));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Authenticated), result.Message);
            Assert.That(result.Identity!.UserId, Is.EqualTo(5));
            Assert.That(_h.Fake.Requests.Count(e => e.Path == "/users/logout"), Is.EqualTo(1));
        }

        [Test]
        public async Task ログアウトが例外でも認証済み()
        {
            RespondAuthenticate(() => Authenticate(Accepted, SessionSetCookies));
            RespondWhoAmI(() => FakePleasanter.Json(HttpStatusCode.OK, WhoAmI));
            _h.Fake.Throw(e => e.Path == "/users/logout", () => new HttpRequestException("connection reset"));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Authenticated), result.Message);
            Assert.That(result.Identity!.UserId, Is.EqualTo(5));
            Assert.That(_h.Fake.Requests.Count(e => e.Path == "/users/logout"), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- 空の値

        [TestCase("", Password)]
        [TestCase(LoginId, "")]
        public async Task 空のログインIDかパスワードは問い合わせずにUnauthenticated(string loginId, string password)
        {
            var result = await _connection.VerifyCredentialsAsync(loginId, password);
            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Unauthenticated));
            Assert.That(_h.Fake.Requests, Is.Empty);
            AssertNoSecrets(result);
        }

        [TestCase("")]
        [TestCase("  ")]
        public async Task 空の拡張SQLの名前は問い合わせずに失敗(string name)
        {
            var result = await _connection.VerifyCredentialsAsync(LoginId, Password, null, name);
            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Failed));
            Assert.That(_h.Fake.Requests, Is.Empty);
            AssertNoSecrets(result);
        }

        // ---------------------------------------------------------------- 想定外の応答・通信の失敗

        static IEnumerable<TestCaseData> FailedResponses()
        {
            yield return new TestCaseData(HttpStatusCode.InternalServerError, "{}", "application/json");
            yield return new TestCaseData(HttpStatusCode.ServiceUnavailable, "{}", "application/json");
            yield return new TestCaseData(HttpStatusCode.OK, "<html>login</html>", "text/html");
            yield return new TestCaseData(HttpStatusCode.OK, "{\"StatusCode\":200}", "application/json");
        }

        [TestCaseSource(nameof(FailedResponses))]
        public async Task 想定外の応答(HttpStatusCode code, string body, string mediaType)
        {
            RespondAuthenticate(() => new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, mediaType) });

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password, Code);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Failed), result.Message);
            Assert.That(result.Identity, Is.Null);
            AssertNoSecrets(result);
            Assert.That(AuthenticateCount, Is.EqualTo(1), "やり直さない");
            Assert.That(_h.Fake.Requests, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 送信の例外は失敗でホスト名とパスワードを出さずやり直さない()
        {
            _h.Fake.Throw(_ => true, () => new HttpRequestException("No such host: pleasanter.example.com (" + Password + ")"));

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password, Code);

            Assert.That(result.Status, Is.EqualTo(PleasanterCredentialStatus.Failed));
            Assert.That(result.Message, Does.Not.Contain("example.com"));
            Assert.That(result.Message, Does.Not.Contain("No such host"));
            AssertNoSecrets(result);
            Assert.That(AuthenticateCount, Is.EqualTo(1), "やり直さない");
            Assert.That(_h.Fake.Requests, Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- どの結果でも秘密を出さない

        static IEnumerable<TestCaseData> AllOutcomes()
        {
            yield return new TestCaseData("accepted", PleasanterCredentialStatus.Authenticated);
            yield return new TestCaseData("code", PleasanterCredentialStatus.CodeRequired);
            yield return new TestCaseData("rejected", PleasanterCredentialStatus.Unauthenticated);
            yield return new TestCaseData("unresolved", PleasanterCredentialStatus.Failed);
            yield return new TestCaseData("error", PleasanterCredentialStatus.Failed);
            yield return new TestCaseData("throw", PleasanterCredentialStatus.Failed);
        }

        [TestCaseSource(nameof(AllOutcomes))]
        public async Task どの結果でもパスワードと認証コードを出さない(string kind, PleasanterCredentialStatus expected)
        {
            switch (kind)
            {
                case "accepted":
                    SetUpAccepted();
                    break;
                case "code":
                    RespondAuthenticate(() => Authenticate("[{\"Method\":\"Html\",\"Target\":\"#SecondaryAuthentications\",\"Value\":\"" + Code + "\"}]"));
                    break;
                case "rejected":
                    RespondAuthenticate(() => Authenticate(MessageCommand("Authentication")));
                    break;
                case "unresolved":
                    RespondAuthenticate(() => Authenticate(Accepted, SessionSetCookies));
                    RespondWhoAmI(() => FakePleasanter.Json(HttpStatusCode.Unauthorized, "{\"Message\":\"" + Password + "\"}"));
                    break;
                case "error":
                    RespondAuthenticate(() => FakePleasanter.Error(HttpStatusCode.InternalServerError, Password + " " + Code));
                    break;
                case "throw":
                    _h.Fake.Throw(_ => true, () => new InvalidOperationException(Password + " " + Code));
                    break;
            }

            var result = await _connection.VerifyCredentialsAsync(LoginId, Password, Code);

            Assert.That(result.Status, Is.EqualTo(expected), result.Message);
            AssertNoSecrets(result);
        }
    }
}

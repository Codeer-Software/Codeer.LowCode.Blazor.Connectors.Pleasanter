using LowCodeApp.Server.Extras;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Codeer.LowCode.Blazor.Utils;
using Microsoft.AspNetCore.Authorization;
using LowCodeApp.Client;
using LowCodeApp.Server.Infrastructure;
using Codeer.LowCode.Blazor.Extras.Server.AuditLog;
using Codeer.LowCode.Blazor.Extras.Server.Auth;
using Codeer.LowCode.Blazor.Extras.Server.Mail;
using Microsoft.Extensions.Caching.Distributed;
using LowCodeApp.Server.Sso;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.Extras.Designs;

namespace LowCodeApp.Server.Controllers
{
    [ApiController, AutoValidateAntiforgeryToken]
    [Route("api/account")]
    public class AccountController : ControllerBase
    {
        const string LoginPage = "/login.html";

        readonly DataService _dataService;
        readonly ExternalLoginService _externalLogins;
        readonly IDistributedCache _cache;
        readonly AuditContext _audit;

        public AccountController(DataService dataService, ExternalLoginService externalLogins, IDistributedCache cache, AuditContext audit)
        {
            _dataService = dataService;
            _externalLogins = externalLogins;
            _cache = cache;
            _audit = audit;
        }

        //プリザンターの SSO のセッションは、確かめた時刻が古ければプリザンターに確かめ直す (ログアウト済みなら 401)
        [HttpGet("current_user")]
        public async Task<IActionResult> GetCurrentUser()
        {
            if (await PleasanterSso.RevalidateAsync(HttpContext) != PleasanterSsoRevalidation.Valid) return Unauthorized();
            return Ok(new StringWrapper(LoginPrincipal.GetUserId(User)));
        }

        //antiforgery トークンの Cookie を発行する (login.html とアプリの起動時に取る)
        [HttpGet("antiforgery")]
        public IActionResult Antiforgery()
        {
            CookieAuthentication.AppendAntiforgeryTokenCookie(HttpContext);
            return NoContent();
        }

        //ログイン画面に出すもの (ID/パスワードのフォームの有無・外部 IdP のボタン)。見た目は login.html (Web) と Login.razor (MAUI) で変える
        [HttpGet("login_options")]
        public object LoginOptions()
            => new
            {
                Password = SystemConfig.Instance.AllowPasswordLogin,
                Providers = _externalLogins.Options,
                //プリザンターの SSO を使うとき、index.html はログインしていないブラウザをログイン待ち画面 (sso-login.html) へ送る
                Sso = PleasanterSso.IsEnabled,
                SsoLoginUrl = PleasanterSso.IsEnabled ? PleasanterSso.Settings.LoginUrl : null,
                SsoLogoutUrl = PleasanterSso.IsEnabled && !string.IsNullOrEmpty(PleasanterSso.Settings.LogoutUrl) ? PleasanterSso.Settings.LogoutUrl : null,
                //プリザンターのログイン ID とパスワードでのログインを使うとき、login.html はログイン先にプリザンターを選べるようにする
                PleasanterLogin = PleasanterLogin.IsEnabled,
            };

        //プリザンターのログインを使うシングルサインオンの入口 (ブラウザの遷移。プリザンターのメニューから CLB を開くときなど)。
        //プリザンターでログイン済みなら CLB の Cookie を発行して returnUrl (CLB の中のパス) へ、まだならログイン待ち画面 (sso-login.html) へ送る
        [HttpGet("sso/enter"), Audit(AuditCategory.Authentication)]
        public async Task<IActionResult> SsoEnter(string? returnUrl)
        {
            if (!PleasanterSso.IsEnabled) return NotFound();
            var safe = LocalReturnUrl(returnUrl);
            if (await TrySsoSignInAsync() == SsoSignInResult.SignedIn) return Redirect(safe);
            return Redirect($"/sso-login.html?returnUrl={Uri.EscapeDataString(safe)}");
        }

        //ログイン待ち画面 (sso-login.html) と index.html が呼ぶ。プリザンターでログイン済みなら CLB の Cookie を発行して Authenticated = true を返す
        //(プリザンターのログイン画面は別のオリジンへ戻れないので、CLB の側で待つ)。
        //プリザンターでは確かめられたがユーザーモジュールに登録が無い・別のテナントの人のときは NotRegistered = true (待ち画面は確かめるのをやめて知らせる)
        //待ち画面が繰り返し呼ぶので監査ログの分類は付けない (まだログインしていない結果は記録されない)。
        //プリザンターで本人が確かめられたときだけ TrySsoSignInAsync が認証の分類にする (ログインの成否が記録される)
        [HttpGet("sso/check")]
        public async Task<IActionResult> SsoCheck()
        {
            if (!PleasanterSso.IsEnabled) return NotFound();
            var result = await TrySsoSignInAsync();
            return Ok(new { Authenticated = result == SsoSignInResult.SignedIn, NotRegistered = result == SsoSignInResult.NotRegistered });
        }

        enum SsoSignInResult { NotSignedIn, SignedIn, NotRegistered }

        //届いたプリザンターの Cookie で本人を確かめ、ユーザーモジュールの行に結び付けて Cookie を発行する。
        //TenantId / UserId などはブラウザから受け取らない (プリザンターが解決した値だけを使う)
        async Task<SsoSignInResult> TrySsoSignInAsync()
        {
            var result = await PleasanterSso.VerifyAsync(HttpContext);
            if (result?.Identity == null) return SsoSignInResult.NotSignedIn;
            var identity = result.Identity;
            await _audit.StartAsync(AuditCategory.Authentication, _audit.Event.Action);
            _audit.Event.Detail = $"Provider={PleasanterSso.Provider}; LoginId={identity.LoginId}";

            //別のテナントの人は入れない (待ち画面には未登録と同じに出す)
            if (!PleasanterSso.IsAllowedTenant(identity))
            {
                _audit.Deny($"Provider={PleasanterSso.Provider}; LoginId={identity.LoginId}; TenantId={identity.TenantId}; tenant_mismatch");
                return SsoSignInResult.NotRegistered;
            }

            var account = await FindSsoAccountAsync(identity);
            if (account == null)
            {
                _audit.Deny($"Provider={PleasanterSso.Provider}; LoginId={identity.LoginId}; user_not_registered");
                return SsoSignInResult.NotRegistered;
            }
            _audit.Event.UserId = account.UserId;
            await PleasanterSso.SignInAsync(HttpContext, account, identity);
            return SsoSignInResult.SignedIn;
        }

        //プリザンターのログイン ID を、ユーザーモジュールの外部ログイン名の列 (LoginAccountContractField の ExternalLoginName。空ならログイン名の列) で引く。
        //無くて AutoProvisionUser なら、ログイン ID をログイン名にして行を作る (パスワードは誰も知らない値。ID / パスワードのログインには使えない)。
        //作る行に入るのはログイン名の列だけなので、外部ログイン名がログイン名と別の列の設計では作らない (作った行は外部ログイン名が空で、このログインでも次のログインでも引けない)。
        //同じログイン名の行が既にあれば作らない (別の人の行に入らないように)
        async Task<LoginAccount?> FindSsoAccountAsync(PleasanterIdentity identity)
        {
            var accounts = LoginAccountStore.Create(_dataService.Design.DesignData, _dataService.DbAccess);
            if (accounts == null) return null;
            var account = await accounts.FindByExternalLoginNameAsync(identity.LoginId);
            if (account != null || !PleasanterSso.Settings.AutoProvisionUser || !accounts.HasPassword) return account;
            if (!ExternalLoginNameIsLoginName()) return null;
            if (await accounts.FindByLoginNameAsync(identity.LoginId) != null) return null;
            await accounts.AddAsync(identity.LoginId, Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            return await accounts.FindByExternalLoginNameAsync(identity.LoginId);
        }

        //ユーザーモジュールのログインアカウント契約で、外部ログイン名がログイン名と同じフィールド (または空 = ログイン名の列で引く) か
        bool ExternalLoginNameIsLoginName()
        {
            var design = _dataService.Design.DesignData;
            var contract = design.Modules.Find(design.AppSettings.CurrentUserModuleDesignName)?.Fields.OfType<LoginAccountContractFieldDesign>().FirstOrDefault();
            return contract != null && (string.IsNullOrEmpty(contract.ExternalLoginName) || contract.ExternalLoginName == contract.LoginName);
        }

        //CLB の中のパスだけ (別のサイトへ飛ばさない。"//"・"/\"・タブや改行入りなど、ブラウザが別のサイトと解釈する値は IsLocalUrl が弾く)
        string LocalReturnUrl(string? url)
            => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : "/";

        [HttpPost("login"), Audit(AuditCategory.Authentication)]
        public async Task<IActionResult> Login(LoginInfo? loginInfo)
        {
            if (loginInfo == null) throw new ArgumentException(nameof(loginInfo));
            if (!SystemConfig.Instance.AllowPasswordLogin) return NotFound();
            _audit.Event.Detail = $"LoginName={loginInfo.Id}";

            //ID / パスワードの照合・ロックアウト・二要素認証は PasswordLogin。結果を HTTP と監査ログに写し、通ったら Cookie を発行する
            var login = new PasswordLogin(_dataService.Design.DesignData, _dataService.DbAccess, _cache,
                SystemConfig.Instance.LoginLockout, SystemConfig.Instance.TotpLogin, SystemConfig.Instance.EmailOtpLogin,
                message => new MailDispatcher(SystemConfig.Instance.Mail, MailSenderTable.Create).SendAsync(SystemConfig.Instance.EmailOtpLogin.MailInfraName, message));
            var result = await login.VerifyAsync(loginInfo.Id, loginInfo.Password, loginInfo.TwoFactorCode);

            if (result.IsDenied) _audit.Deny($"LoginName={loginInfo.Id}; {result.Detail}");
            else if (result.Detail != null) _audit.Event.Detail += $"; {result.Detail}";

            switch (result.Status)
            {
                case PasswordLoginStatus.NotAvailable: return NotFound();
                case PasswordLoginStatus.Locked: return StatusCode(StatusCodes.Status429TooManyRequests);
                case PasswordLoginStatus.Unauthorized: return Unauthorized();
                case PasswordLoginStatus.TwoFactor: return Ok(result.Response);   //登録情報・コードの要求・不一致: サインインしない
            }

            //監査ログのユーザー Id は Cookie を発行するときだけ入れる (二要素認証待ちの行には入れない)
            var account = result.Account!;
            _audit.Event.UserId = account.UserId;

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                LoginPrincipal.Create(account.UserId, account.DisplayName, sessionStamp: account.SessionStamp),
                new AuthenticationProperties { IsPersistent = loginInfo.IsPersistent });

            return Ok(result.Response);
        }

        //プリザンターのログイン ID とパスワードでログイン (login.html でログイン先にプリザンターを選んだとき)。
        //受け取ったログイン ID・パスワード (・認証コード) をプリザンターに渡して確かめてもらい、プリザンターが解決した本人をユーザーモジュールの行に結び付けて Cookie を発行する。
        //応答は login と同じ形 (login.js を共用): 401 = 認められなかった / 429 = ロック中 / 503 = 確かめられない /
        //200 の Status: ok = 入った・code = 認証コードを求める・invalid_code = 認証コードつきで認められなかった・not_registered = 別のテナントの人。
        //このアプリに登録の無いログイン ID は、プリザンターに渡さずに 401
        [HttpPost("pleasanter_login"), Audit(AuditCategory.Authentication)]
        public async Task<IActionResult> PleasanterSignIn(LoginInfo? loginInfo)
        {
            if (loginInfo == null) throw new ArgumentException(nameof(loginInfo));
            if (!PleasanterLogin.IsEnabled) return NotFound();
            var loginId = loginInfo.Id ?? string.Empty;
            var detail = $"Provider={PleasanterLogin.Provider}; LoginId={loginId}";
            _audit.Event.Detail = detail;

            //プリザンターに渡す前に、入力されたログイン ID でこのアプリのユーザーを引く。登録の無い ID はプリザンターに渡さない
            //(どのみち入れない。プリザンターに届く試行を、必ずこのアプリのユーザー 1 人の失敗として数えるため)
            var accounts = LoginAccountStore.Create(_dataService.Design.DesignData, _dataService.DbAccess);
            var entered = accounts == null || string.IsNullOrWhiteSpace(loginId) ? null : await accounts.FindByExternalLoginNameAsync(loginId);

            //失敗が続いたらこのアプリでも受け付けない (プリザンターの既定はロックアウトなし。その設定だけに頼らない)。
            //入力された名前とユーザーの Id の両方で数える: プリザンターはログイン ID を DB の照合順序で引くので、名前だけだと同じ人に当たる別の表記で回数を分けられる
            var lockout = new LoginLockout(SystemConfig.Instance.LoginLockout, _cache);
            var lockoutKey = PleasanterLogin.LockoutKey(loginId);
            if (!await lockout.TryStartAttemptAsync(lockoutKey, entered?.UserId))
            {
                _audit.Deny($"{detail}; locked");
                return StatusCode(StatusCodes.Status429TooManyRequests);
            }
            if (entered == null)
            {
                _audit.Deny($"{detail}; user_not_registered");
                return Unauthorized();
            }

            //プリザンターが解決した本人のユーザーの行まで読む。途中の例外 (DB の障害など) は失敗に数えない
            PleasanterCredentialResult? result;
            LoginAccount? account = null;
            try
            {
                result = await PleasanterLogin.VerifyAsync(HttpContext, loginId, loginInfo.Password ?? string.Empty, loginInfo.TwoFactorCode);
                if (result?.Identity != null) account = await accounts!.FindByExternalLoginNameAsync(result.Identity.LoginId);
            }
            catch
            {
                //取り消しの失敗で元の例外を隠さない
                try { await lockout.CancelAttemptAsync(lockoutKey, entered.UserId); } catch { }
                throw;
            }

            //失敗として数えるのは、プリザンターが認めなかったときだけ
            if (result?.Identity == null)
            {
                if (result?.Status != PleasanterCredentialStatus.Unauthenticated) await lockout.CancelAttemptAsync(lockoutKey, entered.UserId);
                switch (result?.Status)
                {
                    case PleasanterCredentialStatus.CodeRequired:
                        _audit.Event.Detail += "; code_required";
                        return Ok(new { Status = "code" });
                    case PleasanterCredentialStatus.Unauthenticated:
                        _audit.Deny($"{detail}; {result.Message}");
                        return string.IsNullOrEmpty(loginInfo.TwoFactorCode) ? Unauthorized() : Ok(new { Status = "invalid_code" });
                    default:
                        _audit.Deny($"{detail}; unavailable");
                        return StatusCode(StatusCodes.Status503ServiceUnavailable);
                }
            }

            //ここから先は渡されたログイン ID ではなく、プリザンターが解決した本人で決める
            var identity = result.Identity;
            if (!PleasanterLogin.IsAllowedTenant(identity))
            {
                //失敗でもサインインでもない回: 数えた分を外すだけ (回数は戻さない)
                await lockout.CancelAttemptAsync(lockoutKey, entered.UserId);
                _audit.Deny($"{detail}; TenantId={identity.TenantId}; tenant_mismatch");
                return Ok(new { Status = "not_registered" });
            }
            //プリザンターが解決した本人のユーザーが、失敗を数えたユーザーと同じときだけ入れる (違う人の回数で試させない)
            if (account == null || account.UserId != entered.UserId)
            {
                await lockout.CancelAttemptAsync(lockoutKey, entered.UserId);
                _audit.Deny($"{detail}; user_not_registered");
                return Ok(new { Status = "not_registered" });
            }
            _audit.Event.UserId = account.UserId;
            await lockout.ResetAsync(lockoutKey, entered.UserId);
            await PleasanterLogin.SignInAsync(HttpContext, account, identity);
            return Ok(new { Status = "ok" });
        }

        //外部 IdP でログイン。IdP が本人確認した後、ExternalLoginUserResolver がユーザー行に解決して Cookie を発行する。
        //persistent = ログイン状態を保持する。mobile = ネイティブアプリ (Cookie の代わりに使い捨てチケットを返す)
        [HttpGet("login/{provider}"), Audit(AuditCategory.Authentication)]
        public IActionResult ExternalLogin(string provider, string? returnUrl, bool mobile = false, bool persistent = false)
            => _externalLogins.Challenge(this, provider, returnUrl, mobile, persistent);

        //ネイティブアプリ: システムブラウザで受け取った使い捨てチケットを認証 Cookie に交換する
        [HttpPost("login_ticket"), Audit(AuditCategory.Authentication)]
        public async Task<IActionResult> LoginTicket(LoginTicket? ticket)
        {
            var redeemed = await _externalLogins.RedeemMobileTicketAsync(ticket?.Ticket);
            if (redeemed == null) return Unauthorized();
            _audit.Event.UserId = redeemed.Value.User.UserId;
            _audit.Event.Detail = $"Provider={redeemed.Value.Provider}";

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                LoginPrincipal.Create(redeemed.Value.User.UserId, redeemed.Value.User.UserName, redeemed.Value.Provider, redeemed.Value.User.SessionStamp),
                new AuthenticationProperties { IsPersistent = true });

            return Ok();
        }

        //外部 IdP でサインインしたセッションは IdP 側のログアウトにブラウザ遷移が要るので、Cookie を残したまま遷移先 URL を返す
        [Authorize]
        [HttpPost("logout"), Audit(AuditCategory.Authentication)]
        public async Task<IActionResult> Logout(bool mobile = false)
        {
            //プリザンターの SSO: CLB からだけサインアウトしてログイン待ち画面へ (自動では入り直さない。プリザンターからのログアウトは待ち画面のリンク)
            if (!mobile && PleasanterSso.IsEnabled && PleasanterSso.IsSsoPrincipal(User))
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Ok(new LogoutResult { Redirect = "/sso-login.html?prompt=1" });
            }
            if (!mobile)
            {
                var provider = await _externalLogins.GetSignOutProviderAsync(User);
                if (provider != null) return Ok(new LogoutResult { Redirect = $"/api/account/logout/{provider}" });
            }

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Ok(new LogoutResult());
        }

        //Cookie を破棄し IdP のセッションも終わらせてログイン画面へ戻る (GET: ブラウザ遷移)
        [HttpGet("logout/{provider}"), Audit(AuditCategory.Authentication)]
        public async Task<IActionResult> ExternalLogout(string provider)
        {
            if (Request.Headers["Sec-Fetch-Site"] == "cross-site") return Redirect("/");
            return await _externalLogins.SignOutAsync(this, provider, LoginPage);
        }
    }
}

using System.Security.Claims;
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;
using Codeer.LowCode.Blazor.Extras.Server.Auth;
using LowCodeApp.Server.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace LowCodeApp.Server.Sso
{
    /// <summary>
    /// プリザンターのログイン ID とパスワードでのログインの、確認と Cookie の発行。
    /// 照合はプリザンターが行う (CLB はパスワードを照合しない・保存しない・ログに出さない)。
    /// Cookie はパスワードのログインと同じ形 (LoginPrincipal。ユーザー Id はユーザーモジュールの行の Id) に、ログインの方法 "PleasanterLogin" を足す。
    /// </summary>
    public static class PleasanterLogin
    {
        //Cookie に入れるログインの方法の名前 (外部 IdP・SSO の名前と重ならないもの)
        public const string Provider = "PleasanterLogin";

        public static PleasanterLoginSettings Settings => SystemConfig.Instance.PleasanterLogin;

        public static bool IsEnabled => Settings.IsEnabled;

        /// <summary>
        /// ログイン ID・パスワード (・認証コード) をプリザンターに渡して確かめる。問い合わせ先はプリザンターのデータソースの接続文字列の Url。
        /// null はプリザンターのデータソースが無い・TenantId が未設定 (確かめられないのと同じに扱う)。
        /// 本人のテナントが TenantId と同じかは呼ぶ側が IsAllowedTenant で見る (違えば入れない)。
        /// </summary>
        public static async Task<PleasanterCredentialResult?> VerifyAsync(HttpContext ctx, string loginId, string password, string? code)
        {
            if (!IsEnabled) return null;
            var logger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(PleasanterLogin).FullName!);
            //テナントを照合せずに通さない
            if (Settings.TenantId == null)
            {
                logger.LogWarning("Pleasanter login: PleasanterLogin.TenantId is not set. Nobody can sign in.");
                return null;
            }
            var connection = PleasanterConnection.FromDataSources(SystemConfig.Instance.DataSources)
                .FirstOrDefault(e => string.IsNullOrEmpty(Settings.DataSourceName) || e.Settings.Name == Settings.DataSourceName);
            if (connection == null)
            {
                logger.LogWarning("Pleasanter login: there is no Pleasanter data source to verify the credentials.");
                return null;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, Settings.TimeoutSeconds)));
            var result = await connection.VerifyCredentialsAsync(loginId, password, code, cancellationToken: timeout.Token);
            if (result.Status == PleasanterCredentialStatus.Failed)
                logger.LogWarning("Pleasanter login: the credentials could not be verified ({Message}).", result.Message);
            return result;
        }

        /// <summary>失敗の回数を数える名前の鍵 (LoginLockout に渡す)。このアプリのログイン名の記録とは分ける。</summary>
        public static string LockoutKey(string loginId) => "pleasanter:" + loginId.Trim();

        /// <summary>本人のテナントが PleasanterLogin.TenantId と同じか。</summary>
        public static bool IsAllowedTenant(PleasanterIdentity identity)
            => Settings.TenantId == identity.TenantId;

        /// <summary>CLB の認証 Cookie を発行する。長さは OnSigningIn の LimitSession が決める。</summary>
        public static Task SignInAsync(HttpContext ctx, LoginAccount account, PleasanterIdentity identity)
            => ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                LoginPrincipal.Create(account.UserId, string.IsNullOrEmpty(account.DisplayName) ? identity.Name : account.DisplayName, Provider, account.SessionStamp),
                new AuthenticationProperties { IsPersistent = false });

        /// <summary>
        /// このログインで入るセッションなら、SessionHours で終わる Cookie にする (延長しない・ブラウザを閉じると消える)。
        /// 入った後はプリザンターに確かめ直せない (プリザンターのセッションを持たない) ので、長さで区切る。
        /// Cookie を発行するところ (CookieAuthentication の OnSigningIn) が呼ぶ。
        /// </summary>
        public static void LimitSession(ClaimsPrincipal? principal, AuthenticationProperties properties)
        {
            if (LoginPrincipal.GetProvider(principal) != Provider) return;
            properties.IsPersistent = false;
            properties.AllowRefresh = false;
            properties.ExpiresUtc = DateTimeOffset.UtcNow.AddHours(Math.Max(1, Settings.SessionHours));
        }
    }
}

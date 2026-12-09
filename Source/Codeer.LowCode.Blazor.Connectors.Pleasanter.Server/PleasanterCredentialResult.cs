namespace Codeer.LowCode.Blazor.Connectors.Pleasanter.Server
{
    /// <summary>プリザンターのログイン ID とパスワードの確認の結果の種類。</summary>
    public enum PleasanterCredentialStatus
    {
        /// <summary>プリザンターがログインを認めた。<see cref="PleasanterCredentialResult.Identity"/> に本人が入る。</summary>
        Authenticated,
        /// <summary>ログイン ID とパスワードは合っていて、プリザンターが認証コード (認証アプリ・メール) を求めている。コードを付けてもう一度確かめる。</summary>
        CodeRequired,
        /// <summary>
        /// プリザンターがログインを認めなかった (ログイン ID かパスワードか認証コードが違う・無効・ロックアウト・期限切れ・許可されていない IP アドレス)、
        /// または、ここでは続けられない操作を求めた (パスワードの変更・認証アプリの登録・テナントの選択)。
        /// </summary>
        Unauthenticated,
        /// <summary>確かめられなかった (プリザンターにつながらない・応答が想定の形でない)。認証済みとして扱ってはいけない。</summary>
        Failed,
    }

    /// <summary><see cref="PleasanterConnection.VerifyCredentialsAsync"/> の結果。パスワード・認証コード・Cookie の値・API キーは入らない。</summary>
    public sealed class PleasanterCredentialResult
    {
        PleasanterCredentialResult(PleasanterCredentialStatus status, PleasanterIdentity? identity, string message)
        {
            Status = status;
            Identity = identity;
            Message = message;
        }

        public PleasanterCredentialStatus Status { get; }

        public bool IsAuthenticated => Status == PleasanterCredentialStatus.Authenticated;

        /// <summary>本人 (認証済みのときだけ)。プリザンターが解決した値で、渡したログイン ID の写しではない。</summary>
        public PleasanterIdentity? Identity { get; }

        /// <summary>認証済みでない理由 (ログ用。利用者に見せる文言ではない)。認証済みなら空。</summary>
        public string Message { get; }

        internal static PleasanterCredentialResult Authenticated(PleasanterIdentity identity) => new(PleasanterCredentialStatus.Authenticated, identity, string.Empty);
        internal static PleasanterCredentialResult CodeRequired() => new(PleasanterCredentialStatus.CodeRequired, null, "Pleasanter requires an authentication code.");
        internal static PleasanterCredentialResult Unauthenticated(string message) => new(PleasanterCredentialStatus.Unauthenticated, null, message);
        internal static PleasanterCredentialResult Failed(string message) => new(PleasanterCredentialStatus.Failed, null, message);
    }
}

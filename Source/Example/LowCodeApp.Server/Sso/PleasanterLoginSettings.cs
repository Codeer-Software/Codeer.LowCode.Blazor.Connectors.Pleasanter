namespace LowCodeApp.Server.Sso
{
    /// <summary>
    /// プリザンターのログイン ID とパスワードでのログイン (appsettings の PleasanterLogin)。秘密の値は持たない。
    /// ログイン画面で受け取ったログイン ID・パスワード (・認証コード) を、サーバーからプリザンターに渡して確かめてもらう。
    /// プリザンターの Cookie を使う SSO (PleasanterSso) と違い、CLB とプリザンターが別のホストでも使える。
    /// </summary>
    public class PleasanterLoginSettings
    {
        /// <summary>使うか。true ならログイン画面でログイン先にプリザンターを選べる。</summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// 確かめてもらうプリザンターのデータソースの名前 (DataSources の Name)。問い合わせ先はその接続文字列の Url。
        /// 空なら最初のプリザンターのデータソース。
        /// </summary>
        public string DataSourceName { get; set; } = string.Empty;

        /// <summary>
        /// 入れるプリザンターのテナントの ID (必須)。本人のテナントがこれと違えば入れない。
        /// 未設定なら誰も入れない (設定の誤りとしてログに警告)。
        /// </summary>
        public int? TenantId { get; set; }

        /// <summary>
        /// このログインで入ったセッションの長さ (時間)。過ぎたらログインし直す (操作を続けても延長しない・「ログイン状態を保持する」も効かない)。
        /// 入った後にプリザンターで利用者を無効にしても CLB には伝わらないので、長くしすぎない。
        /// </summary>
        public int SessionHours { get; set; } = 8;

        /// <summary>プリザンターへの問い合わせのタイムアウト (秒)。</summary>
        public int TimeoutSeconds { get; set; } = 10;

        public bool IsEnabled => Enabled;
    }
}

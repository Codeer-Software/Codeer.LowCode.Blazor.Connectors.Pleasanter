# プリザンター コネクター

プリザンター (Implem.Pleasanter) のサイト (記録テーブル・期限付きテーブル) を、Codeer.LowCode.Blazor のデータソースとして扱うためのライブラリです。
モジュールをプリザンターのサイトに結び付けると、いつもの一覧・検索・詳細・保存の操作がそのままプリザンターの読み書きになります。
URL・JSON・SQL を手で書く必要はありません。

- 一覧・検索・件数・作成・更新・削除: プリザンターの API (`api/items/...`)
- 集計・LinkField 越しの項目での検索と並べ替え: コネクターがプリザンターから読んだレコードで行う
- ExecuteSqlField: プリザンターの拡張 SQL の呼び出し
- 選択肢・リンクの取り込み (デザイナ)・プリザンターのログインを使うシングルサインオンの部品
- 認証: 連携用の利用者の API キー

プリザンター 1.5.9.1 (DB は PostgreSQL) で動作を確かめています。

## 使い方の流れ

1. プリザンターで連携用の利用者と API キーを用意する
2. アプリとデザイナにプリザンターのデータソースを書く (使うサイトを並べる)
3. アプリとデザイナにコネクターを組み込む (1 行ずつ)
4. デザイナでメタ情報を取り込み、DB のテーブルと同じ手順でサイトからモジュールを作る

## 1. プリザンター側の準備

- **連携用の利用者と API キー**: アプリがつなぐための利用者を作り、その利用者で API キーを作ります (プリザンターの「API の設定」)
- **アクセス権を絞る**: 連携用の利用者には、アプリから扱うサイトだけを読み書きできる権限を付けます
- **https**: プリザンターを `https://` で公開します (API キーを要求ごとに送るため、コネクターは `localhost` 以外への `http://` の接続を受け付けません)。
  正式な証明書を入れられず、自己署名の証明書のまま使うときは、接続文字列に `CertificateThumbprint` を書きます (下の「自己署名の証明書のとき」)

プリザンターで読み書きする主体は、この連携用の利用者です。アプリにログインした利用者ごとの権限は、モジュールの権限設定で決めます。

## 2. データソース

アプリの `appsettings.json` とデザイナの設定の DataSources に、DB と同じ並びで書きます。`ConnectionString` を `Provider=Pleasanter;` で始めたものがプリザンターのデータソースです。

```json
{
  "DataSources": [
    {
      "Name": "Pleasanter",
      "DataSourceType": "Connector",
      "ConnectionString": "Provider=Pleasanter;Url=https://example.com/pleasanter/;ApiKey=xxxxxxxx;Sites=Customers:1300,Projects:1200"
    }
  ]
}
```

`DataSourceType` は `Connector` にします (SQL のデータソースではないデータソースの種別です。プリザンターのデータソースかどうかは `ConnectionString` の `Provider=Pleasanter` で決まります)。

| キー | 必須 | 内容 |
|---|---|---|
| `Provider` | ○ | `Pleasanter` |
| `Url` | ○ | プリザンターのアプリのルート (仮想ディレクトリまで)。`https://` で始める。`http://` は `localhost`・`127.0.0.1` のときだけ使えます。リダイレクトには従わないので、転送された先の最終の URL を書きます |
| `ApiKey` | ○ | 連携用の利用者の API キー |
| `Sites` | ○ | 使うサイトを `表名:サイトID` で並べる。**表名はここで付ける名前**で、モジュールの DbTable になります (英数字と `_`)。ここに無いサイトは読み書きしません |
| `MaxRows` | | コネクターが全部読むときに受け取る行の上限。既定 10000。超えると (黙って切り捨てずに) エラーになります |
| `TimeoutSeconds` | | 1 回の要求のタイムアウト (秒)。既定 100。上限 2147483 |
| `EmptyDate` | | プリザンターが空の日付として返す値。既定 `1899-12-30`。通常は書きません (General.json の MinTime の値ではありません) |
| `CertificateThumbprint` | | 信頼するサーバー証明書の拇印 (SHA-256 の 64 桁か SHA-1 の 40 桁の 16 進。`:` と空白は無視・大文字小文字は問わない)。プリザンターが自己署名の証明書のときだけ書きます (下の「自己署名の証明書のとき」)。省略すると OS の証明書の検証だけです |

- 表名をサイト ID と分けてあるので、検証と本番でサイト ID が違っても、接続文字列の `Sites` を変えるだけでデザインはそのまま使えます
- 書き方の誤りは既定値にせずエラーにします。`Sites` の誤りは、誤っている部分が表名と ID に使える文字 (英数字・`_`・`:`・空白) だけで 60 文字までのときに限ってエラーの文言に出します。
  それ以外 (区切りの `;` を `,` と書き誤って、`ApiKey=...` などほかの項目の値が `Sites` に紛れ込んだときなど) は、どの部分かを出さずに「`Sites` の項目に誤りがある」とだけ出します
- API キーは DB の接続文字列と同じ扱いにしてください (デザインのファイルやリポジトリに入れない。運用環境では環境変数やシークレットストアから渡す)

### 自己署名の証明書のとき

社内のネットワークなどで、プリザンターの https に自己署名の証明書を使っていると、OS の検証に通らないのでそのままではつながりません
(エラーは `ServiceUnavailable`。下の「エラー」)。正式な証明書を入れられないときは、その証明書の拇印を `CertificateThumbprint` に書きます。

```
Provider=Pleasanter;Url=https://pleasanter.example.local/pleasanter/;ApiKey=xxxxxxxx;Sites=Customers:1300;CertificateThumbprint=<拇印>
```

- OS の検証に通る証明書は、今までどおりそのまま通ります。通らないときだけ、サーバーの証明書の拇印が `CertificateThumbprint` と一致すれば信頼します
- 拇印の違う証明書は拒否します (API キーを送る前に止まります)。証明書の検証を無効にする設定はありません (つなぎ先になりすましたサーバーに API キーが渡らないように、信頼するのは指定した 1 枚だけです)
- 桁数・文字が正しくない拇印は、接続を作るときにエラーになります
- プリザンターの証明書を入れ替えた・作り直したら、拇印も書き換えます (書き換えるまでつながりません)。正式な証明書に入れ替えたら、`CertificateThumbprint` は消してかまいません
- 連携用の接続と、プリザンターのログインを使うシングルサインオンの確認 (下の「プリザンターのログインを使うシングルサインオン」) の両方に効きます

拇印の調べ方 (どれも、アプリを動かすマシンからプリザンターへつないで、相手が出す証明書を見ます。証明書の作り直しに備えて、プリザンターのサーバーの管理者に拇印を確かめてもらうとより確実です):

- PowerShell (SHA-256。`pleasanter.example.local` をプリザンターのホスト名に):
  ```powershell
  $tcp = [System.Net.Sockets.TcpClient]::new('pleasanter.example.local', 443)
  $ssl = [System.Net.Security.SslStream]::new($tcp.GetStream(), $false, { $true })
  $ssl.AuthenticateAsClient('pleasanter.example.local')
  [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($ssl.RemoteCertificate).GetCertHashString('SHA256')
  $ssl.Dispose(); $tcp.Dispose()
  ```
- openssl (SHA-256):
  ```
  openssl s_client -connect pleasanter.example.local:443 -servername pleasanter.example.local </dev/null 2>/dev/null | openssl x509 -noout -fingerprint -sha256
  ```
  `SHA256 Fingerprint=AB:CD:...` の `=` より後ろをそのまま書けます (`:` は無視します)
- ブラウザ: プリザンターの URL を開き、アドレスバーの警告から証明書を表示して、「拇印」(SHA-1) か「SHA-256 フィンガープリント」を写します

## 3. 組み込み

| プロジェクト | パッケージ |
|---|---|
| アプリ (サーバー) | `Codeer.LowCode.Blazor.Connectors.Pleasanter.Server` |
| アプリ (画面。テンプレートの `Client.Shared`) | `Codeer.LowCode.Blazor.Connectors.Pleasanter` (添付のフィールドを使うときだけ) |
| デザイナ | `Codeer.LowCode.Blazor.Connectors.Pleasanter.Designer` |

### アプリ (サーバー)

`ModuleDataIO` に渡す `DbAccessor` (Codeer.LowCode.Blazor.DbAccess の型) の `Connectors` に、プリザンターのコネクター (`PleasanterConnector`) を渡します。
プリザンターのデータソース 1 つにコネクターを 1 つ作ります。

```csharp
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Server;

var metadataFile = PleasanterMetadataFile.FromDeployedDesign(SystemConfig.Instance.DesignFileDirectory);
DbAccess = new DbAccessor(SystemConfig.Instance.DataSources)
{
    Connectors = PleasanterConnection.FromDataSources(SystemConfig.Instance.DataSources).Select(e => new PleasanterConnector(e, metadataFile)).ToArray(),
};
ModuleDataIO = new CustomizedModuleDataIO(Design.DesignData, this, DbAccess, TemporaryFileManager);
```

`PleasanterConnector` の 2 つ目の引数で、サイトの定義 (メタ情報) を配られたデザインから読みます (下の「メタ情報はファイルから読む」)。
モジュールを読み書きするほかの機能 (AI チャットのデータアクセスなど) にも、同じ `DbAccess` を渡してください。

添付のフィールドを使うときは、下の「添付ファイル」の組み込みも足します。

### デザイナ

`IDbAccessorFactory` の実装で、`DbAccessor` の `Connectors` にプリザンターのコネクターを渡します。

```csharp
using Codeer.LowCode.Blazor.Connectors.Pleasanter.Designer;

public class DbAccessorFactory : IDbAccessorFactory
{
    public IDbAccessor Create(DataSource[] dataSources)
        => new DbAccessor(dataSources) { Connectors = PleasanterDesignerInitializer.CreateConnectors(dataSources) };
}
```

デザイナのアプリの `OnStartup` に 2 行足します。

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    PleasanterDesignerInitializer.Initialize(DesignerEnvironment);   //base.OnStartup より前
    base.OnStartup(e);
    PleasanterDesignerInitializer.Setup(DesignerEnvironment);        //base.OnStartup の後
}
```

プリザンター以外のデータソースは、包んだ `DbAccessor` がこれまでどおり処理します。

組み込んだアプリとデザイナの見本は [Source/Example](../Source/Example) にあります ([Example.md](Example.md))。

### メタ情報はファイルから読む

デザイナとアプリは、プリザンターのサイトの定義 (メタ情報) をファイル `pleasanter.<データソース名>.metadata.json` から読みます。
ファイルはデザインのプロジェクトの**サーバー専用ファイル** (ServerFiles) に置かれ、デザインと一緒にアプリへ配られます (画面には送られません)。
デザイナもアプリも、動いている間にプリザンターへサイトの設定を取りに行くことはありません。

- **取り込み・更新**: デザイナのメニュー **Tools > プリザンターのメタ情報を更新**。`Sites` に並べたサイトの定義をプリザンターから取り直してファイルに保存します。
  最初の 1 回と、プリザンター側で項目・選択肢・リンクを変えたとき、`Sites` を変えたときに実行してください。ファイルが無いうちは、プリザンターの表はデザイナに出ません
- **ファイルが無いとき**: プリザンターのデータソースを使うモジュールがあるのにメタ情報のファイルが無い (表が 1 つも読めない) と、デザインチェックにモジュールごとの「テーブル … が存在しません」と一緒に
  「プリザンターのデータソース '<データソース名>' のメタ情報がありません。メニューの Tools > プリザンターのメタ情報を更新 を実行してください。」が出ます。メニューで更新すれば、どちらの指摘も消えます
- **接続文字列が誤っているとき** (必須の項目が無い・書き方の誤りなど): デザイナはそのままプロジェクトを開けます (開いたときに「データベース '<データソース名>' へ接続できません。」のトーストが出て、そのデータソースの表は出ません)。デザインチェックに
  「プリザンターのデータソース '<データソース名>' の接続文字列に誤りがあります: <理由>」が出ます (理由は誤っている項目と書き方。項目の値は出しません。例外は `Sites` の誤っている部分で、表名と ID に使える文字だけのときに限って出します (上の「2. データソース」))。このときメタ情報の案内は出ません。
  メニューの更新も同じ理由のエラーのメッセージになります。接続文字列を直してから更新してください
- **アプリへの反映**: 更新したら、デザインをいつもどおりデプロイします。アプリは新しいデザインに入ったファイルを次の要求から使います (再起動は要りません)
- **中身**: サイトごとの表名・サイト ID・種類・キーの列と、列の名前・種類・読み取り専用かどうか・空を持てるか・項目名・選択肢・リンク先です。接続先や API キーは入りません。
  デザインのファイルと一緒にリポジトリへ入れておけば、プリザンターに接続できない環境でもデザインできます
- サイト ID は、アプリでは接続文字列の `Sites` のものを使います (検証で書き出したファイルを、サイト ID の違う本番でもそのまま使えます)
- モジュールが使う表がファイルに無いと、アプリはエラーになります (メタ情報を更新してデプロイし直すよう案内が出ます)
- 更新に失敗したときは、前のファイルがそのまま残ります

## 4. モジュールを作る

デザイナのデータソースに、`Sites` に並べたサイトが DB のテーブルと同じように並びます。テーブルからモジュールを作るのと同じ手順で作れます。

| モジュールの設定 | プリザンターでは |
|---|---|
| DataSourceName | プリザンターのデータソース名 |
| DbTable | `Sites` で付けた表名 (プリザンターのサイト名ではありません) |
| フィールドの DbColumn | プリザンターの内部の列名 (`Title`・`ClassA`・`NumA`・`DateA`・`DescriptionA`・`CheckA`・`Status` など)。画面の項目名ではありません |
| Id フィールド | DbColumn は記録テーブルなら `ResultId`、期限付きテーブルなら `IssueId` |

- Id はプリザンターが採番します。Id フィールドを手入力にしないでください
- 拡張の項目 (`ClassA` など) は、サイトのエディタか一覧に出している項目だけが列になります。プリザンターの API がそれ以外の項目の値を返さないためです
- 使う列だけをフィールドにしてください。フィールドにしていない列は読みも書きもしません
- 一覧には表示件数を設定してください。件数を絞らない読み出しは `MaxRows` を超えるとエラーになります

### コメント

列 `Comments` でプリザンターのレコードのコメントを扱えます (TextField)。

- 読むと、プリザンターが返すコメントの一覧がそのまま (JSON の文字で) 入ります。新しい順で、コメントが無ければ `[]` です
- 文字を入れて保存すると、その文字がコメント 1 件として足されます。前のコメントは変わりません (消す・直すことはできません)。空のまま保存しても何も起こりません
- 読み込んだレコードでは、フィールドにコメントの一覧の JSON が入っています。その中身を書き換えて保存すると、書き換えた文字全体が 1 件のコメントとして足されます (変えずに保存すれば何も送りません)。
  既存のレコードの画面では表示専用にし、入力させるのは新規作成の画面 (最初のコメント) にしてください
- 検索の条件・並べ替え・集計には使えません (エラーになります)

### 添付ファイル

添付の項目 (`AttachmentsA`…) は、ツールボックスの「プリザンターの添付」フィールドで扱います (本体の FileField は使えません)。
1 つのフィールドで、その項目のファイルの一覧・ダウンロード・追加 (複数)・削除ができます。

| 設定 | 内容 |
|---|---|
| DbColumn | 添付の項目 (`AttachmentsA` など)。サイトのエディタか一覧に出している項目だけが列になります |
| 1 ファイルの上限 (MB) | 画面でファイルを足すときの確かめです。これを超えるファイルは画面で足せません (入力エラー)。既定 10。サーバーでは確かめません (サーバー側の上限は下の 2 つ) |

- 画面: ファイル名と大きさが並び、保存済みのファイルはクリックでダウンロードできます。編集できるときは「ファイルを追加」で足し、ごみ箱のボタンで削除の印を付けます (もう一度押すと外れます)。
  足したファイル・削除の印は**保存したときに**プリザンターへ送られます。新しいレコードでもファイルを足して一緒に保存できます (ダウンロードは保存の後)
- 一覧の列に置くと、ファイル名だけが並びます。一覧の列の「ユーザーによる並べ替え」はオフにしてください (この項目では並べ替えられません)
- 表示専用・無効・権限は、ほかのフィールドと同じです。検索の条件・並べ替え・集計には使えません
- レコードのコピーでは添付は写りません (コピーしたレコードは添付なしで始まります)
- 保存の後に画面を読み直さない保存 (AutoSubmitField の自動保存など) の直後は、そのとき足したファイルを消せません (ダウンロードもできません)。画面を読み直すと消せます。
  自動保存の送信中に、その保存で送っているファイルを取り消しても、ファイルはプリザンターに付きます (保存の後は名前だけ並びます)
- 一度に選べるファイルは 100 個までです (超えると入力エラーになり、1 つも足しません)
- 添付を足した保存がエラーになったとき (応答を受け取れず結果が分からないときも) は、プリザンター側の書き込みだけ済んでいることがあります (ロールバックしないため。下の「保存」)。
  画面は足したファイルを未保存のまま持っているので、そのまま保存し直すと同じファイルがもう一度付きます (新しいレコードなら、レコードがもう一度作られます)。プリザンターのレコードを確かめてから保存し直してください
- 値はファイルの一覧の JSON の文字です (`[{"Guid","Name","Size"}...]`)。このフィールドは値とファイルの操作をスクリプトに出していません。
  サーバーのコードで `ModuleDataIO` から保存するときは、足すファイルを `{"Name","ContentType","Base64"}`、消すファイルを `{"Guid","Deleted":true}` の要素にします。
  それ以外の要素は送られないので、読んだ値をそのまま保存しても何も変わりません。消せるのはそのレコードのその項目のファイルだけです
- ファイルの中身は保存の要求に入ります。大きなファイルを扱うときは、アプリの要求の大きさの上限も合わせてください (ASP.NET Core の既定はおよそ 30 MB)。
  プリザンターの項目の設定 (大きさの上限 `LimitSize` など) を超えると、保存がエラーになります。サーバー側で効く上限はこの 2 つです (「1 ファイルの上限」は画面での確かめだけ)

**組み込み** (アプリに 3 か所):

1. 画面のプロジェクト (テンプレートの `Client.Shared`) に `Codeer.LowCode.Blazor.Connectors.Pleasanter` を追加し、画面とサーバーの起動時にフィールドを読み込みます (本体はデザインのフィールドの型を、読み込み済みのアセンブリから探すため)

   ```csharp
   PleasanterFieldsInitializer.Initialize();   //画面: AppInfoService のコンストラクタ / サーバー: Program.cs
   ```

2. ダウンロードの口をアプリ (サーバー) の Controller に置きます。パスは `PleasanterAttachmentsFieldDesign.DownloadUrl`、判定は `PleasanterAttachments.GetAttachmentAsync` がします
   (現在の利用者の権限でそのレコードのそのフィールドを読み、そこにあるファイルのときだけ中身を返す。読めなければ null)

   ```csharp
   [Authorize]
   [ApiController]
   public class PleasanterAttachmentsController(DataService dataService) : ControllerBase
   {
       [HttpGet(PleasanterAttachmentsFieldDesign.DownloadUrl)]
       public async Task<IActionResult> DownloadAsync(string? module, string? id, string? field, string? guid)
       {
           var file = await PleasanterAttachments.GetAttachmentAsync(dataService.DbAccess, dataService.ModuleDataIO, dataService.Design.DesignData, module, id, field, guid);
           if (file == null) return NotFound();
           Response.Headers.XContentTypeOptions = "nosniff";
           return File(file.Content, "application/octet-stream", SafeFileName(file.FileName));   //SafeFileName は Example の Controller
       }
   }
   ```

   ファイル名は利用者が付けたものなので、応答のヘッダに入れる前に制御文字やパスの区切りを外してください。
   ファイル名と Guid だけで中身を返す口は作らないでください (連携用の API キーは、テナント内のどの添付も読めます)

3. `ModuleDataIO` に渡した `IDbAccessor` (上のコネクターを渡した `DbAccessor`) を Controller から使えるようにします (Example では `DataService` の `DbAccess` プロパティ)

デザイナは `PleasanterDesignerInitializer.Initialize` がフィールドをツールボックスに出すので、足すものはありません。

### 列の種類

| プリザンターの項目 | 列の型 | フィールド |
|---|---|---|
| `Title`・`Body`・分類 (`ClassA`…)・説明 (`DescriptionA`…) | 文字列 | TextField (`Body`・説明は複数行) |
| 数値 (`NumA`…)・`Status`・`Manager`・`Owner`・`WorkValue`・`ProgressRate` など | 数値 | NumberField (表示の書式 `Format` を付けると、`8.0000` のような小数の桁が整います) |
| 日付 (`DateA`…) で書式が年月日のもの | 日付 | DateField |
| 日付で時刻を持つもの・`StartTime`・`CompletionTime`・`CreatedTime`・`UpdatedTime` | 日時 | DateTimeField (SaveAsUtc はオフのまま) |
| チェック (`CheckA`…) | 真偽 | BooleanField |
| 添付 (`AttachmentsA`…) | 文字列 (ファイルの一覧の JSON) | プリザンターの添付 (上の「添付ファイル」) |

- **日時は時差を持たない値として読み書きします。** プリザンターの日時は、API キーの利用者のタイムゾーンでの値のまま読み書きされます。DateTimeField の SaveAsUtc はオンにしないでください (ずれます)
- 年月日の日付の項目に時刻の入った値がある (API などで時刻つきで書かれた) ときも、日付として読み、検索でもその日として扱います。
  ただし並べ替えはプリザンターが行うので、同じ日の中の順は入っている時刻の順になります
- 数値の項目は、プリザンターの項目の設定で空を許していなければ、空にすると 0 になります
- チェックの項目は空を持ちません (空はチェックなし)
- `Manager`・`Owner`・`Creator`・`Updator` はプリザンターの利用者の ID です (名前にはなりません)
- プリザンターで入力必須の項目も、列としては空を許す形で見えます。必須かどうかは保存のときにプリザンターが確かめます。画面で先に止めたいときは、フィールドを必須にしてください

### 選択肢

メタ情報の更新のときに、項目の選択肢 (値と表示の並び) も取り込みます。

- 画面では、選択肢を CLB の Enum の定義に写し、フィールドを Enum の選択 (SelectField) にします。保存するのは値、画面に出るのは表示です
- 分類の項目 (`ClassA` など) は、値をそのまま Enum のメンバーにします
- 数値の項目 (`Status` の状況など) は、Enum の値の型を数値にして (`"ValueType": "Number"`)、メンバーの名前を表示、値を数字にします。画面には「受注」のような表示が出て、プリザンターには数字が保存されます。検索の条件にも使えます
- 選択肢の中身を画面のたびにプリザンターから読むことはしません。プリザンターで選択肢を変えたら、メタ情報を更新して Enum の定義を直してください
- 利用者・組織から選ぶ項目の選択肢は取り込みません (値は ID のままです)

### 読み取り専用の列

キー (`ResultId` / `IssueId`)・`Ver`・`Creator`・`Updator`・`CreatedTime`・`UpdatedTime`・`RemainingWorkValue` (残作業量。作業量と進捗率からプリザンターが計算する) は読み取り専用の列です。

- レイアウトで表示専用 (IsViewOnly) にして置きます。値は保存のあとで読み直すと出ます
- 新しいレコードの保存では、キー以外の読み取り専用の列に値があっても送りません (プリザンターが決めます)。作成日時などを表示しているモジュールでも、レコードのコピー (CopyModuleButtonField) をそのまま保存できます
- 既存のレコードの保存でこれらの列に値を書こうとするとエラーになります。新しいレコードの保存でキーに値を入れてもエラーになります
- フィールドの名前を `CreatedAt` / `UpdatedAt` / `Creator` / `Updater` / `DeletedAt` / `Deleter` にしないでください。CLB のシステムフィールドになり、CLB が値を書こうとします。
  `UpdatedAt` / `Updater` は更新のたびに、`DeletedAt` / `Deleter` は削除 (論理削除になります) のときに書かれてエラーになります。
  `CreatedAt` / `Creator` は作成のときだけ書かれ、エラーにはなりませんが、CLB が入れた値は送られません (`CreatedTime` の列なら `Created` などの名前にします)

### ほかのサイトとの関係

プリザンターで別のサイトへのリンクにした項目 (選択肢に `[[サイトID]]` を書いた分類の項目) は、メタ情報にリンク先が入ります。

- 相手のサイトも `Sites` に並べ、相手のモジュールを作って LinkField で結びます。項目に入るのは相手のレコードの ID です。一覧・詳細で相手の項目 (会社名など) を表示できます
- 親子 (案件と作業など) は DB の親子と同じ作りです。子のモジュールに親を指す LinkField を置き、親のモジュールに子の一覧 (ListField) を置いて、子の LinkField = 親の Id で絞ります。
  親と子を 1 つの画面で作成・編集できます
- 結べるのは同じプリザンターのデータソースのサイト同士です。プリザンターのサイトと DB のテーブルは結合できません

例は Example の `Project` (案件。取引先へのリンクと作業の一覧) と `WorkTask` (作業) です。

### 楽観ロック

`UpdatedTime` の列に、`OptimisticLocking` のフィールド (版を上げない設定) を結びます。画面を開いたあとにほかの人がプリザンターで更新していれば、保存が止まります。
`Ver` は更新しても上がらないことがあるので、楽観ロックには使いません。動きは下の「保存」を読んでください。

## 動き

### 一覧・検索

モジュールの検索条件・並び・ページング・件数は、プリザンターの一覧の条件 (フィルタ・並び・ページ) になってプリザンターで実行されます。

使える検索条件:

- 比較 (等しい・等しくない・大小・範囲)・部分一致・空欄かどうか・候補のどれか (In)
- 条件の組み合わせ (かつ・または・否定)
- LinkField の値での検索 (例: 作業を案件で絞る)
- LinkField 越しの項目での検索 (例: 案件を取引先の会社名で絞る)
- 子の一覧の項目での検索
- LinkField 越しの項目での並べ替え

プリザンターのフィルタにそのまま書けない条件 (等しくない・否定・空でない・より大きい / より小さい・複数選択の項目の条件など) を含む検索は、
条件を広げてプリザンターから読み、コネクターが絞ります。この読み出しは `MaxRows` までです。件数の多い一覧では、等しい・以上・以下・部分一致・空欄の条件でも絞れるようにしてください。

- LinkField 越しの項目・子の一覧の項目での検索は、コネクターが先に相手のサイトを条件で読んで ID を集め、主のサイトを「集めた値のどれかに一致」で読みます
- LinkField 越しの項目・リンクの項目での並べ替えは、条件に合うレコードを全部読み (`MaxRows` まで)、コネクターが並べてページを切ります。
  空欄は昇順で文字なら先・数値と日付なら後、文字は文字コードの順で、プリザンターの画面の並びと違うことがあります
- ページをまたいでも順序が変わらないよう、並びの最後にキーの列が足されます
- 文字の比較: 等しいは大文字・小文字を区別し、部分一致は区別しません (PostgreSQL のプリザンターで確かめた動き)
- 検索の値が `Own` の文字の条件は、コネクターが読んだレコードで判定します (プリザンターは利用者の項目の `Own` を「API キーの利用者」に読み替えるため)。`Own` はいつも文字の `Own` として比べます

### 集計

集計 (件数・重複なしの件数・合計・平均・最小・最大を項目ごとにまとめる機能) は、プリザンターの API に集計が無いため、
**条件に合うレコードを全部読んでコネクターが計算します** (`MaxRows` まで。超えたらエラー)。条件・集計後の絞り込み・並び・上位の件数・LinkField 越しの項目の軸も使えます。

- 日付の項目を年・四半期 (年度の開始月つき)・月・週 (月曜始まり)・日・時でまとめる集計も使えます。日付の項目に時刻の入った値があっても、その日としてまとめます

例は Example の `AmountByCustomer` (案件の金額を取引先 × 区分で合計するクロス集計) です。

### 保存

| 操作 | プリザンターへの要求 |
|---|---|
| 新規 | レコードの作成。プリザンターが採番した ID が Id になる |
| 更新 | 変更したフィールドだけを更新する |
| 削除 | レコードの削除 |

- 更新・削除は、先にそのサイトにそのレコードがあるか (楽観ロックの条件も含めて) を確かめてから送ります
- 空にした項目は、文字は空・数値は空 (空を持てない項目は 0)・日付はプリザンターの空の日付・チェックはなしで送ります
- 作成では、空の項目は送りません (その項目に何が入るかはプリザンターが決めます。項目に既定値を設定しているサイトでは確かめてください)
- プリザンターの入力の検証で止められたときは、保存がエラーになります
- **プリザンターへの保存はレコード 1 件ごとに確定します。ロールバックはしません。** 同じ保存の中のほかの処理が失敗しても戻りません。
  親と子を一緒に保存する画面や、プリザンターと DB を一緒に書く画面は、途中まで保存された状態が起こりえます。そろっていないと困る組み合わせは、画面を分けてください
- 複数のレコードの追加は 1 件ずつ作ります。途中で失敗したとき、作成済みのレコードは残ります (どのレコードが残ったかは、保存の結果の `UnrevertedRecords` でアプリが受け取れます。Example は利用者へのメッセージに書き添えています)
- **楽観ロックは「先に確かめる」だけです。** 確かめてから書くまでのわずかな間に入った別の更新は防げません
- 楽観ロックで比べる更新日時は秒までです (プリザンターの API が秒までしか返さないため)。読んだのと同じ秒のうちに入った別の更新は、見分けられません
- 書き込みを送ったあと応答を受け取れなかった場合は、実行されたかどうかが分かりません。コネクターはやり直さず (二重に作らないため)、`WriteResultUnknown` のエラーにします。プリザンター側で結果を確かめてください。
  プリザンターにつながる前に失敗したとき (名前を解決できない・接続を拒まれた・TLS でつながらない・プロキシを通れない) は、何も送られていないので `ServiceUnavailable` のエラーです (下の「エラー」)

### ExecuteSqlField (拡張 SQL)

ExecuteSqlField のコマンドの種類をストアドプロシージャにすると、プリザンターの拡張 SQL を呼べます。コマンドのテキストが拡張 SQL の名前 (`Name`) です。SQL 文は実行できません (SQL 文の ExecuteSqlField のあるモジュールは保存もエラーになります)。

- プリザンターの `App_Data/Parameters/ExtendedSqls` に拡張 SQL を置き、API から使えるようにします (`"Api": true`)。連携用の利用者の API キーで呼びます
- 入力のパラメータの名前は、モジュールのフィールドの DbColumn と同じにします (一致しないパラメータは送られません)。その名前が拡張 SQL の中の `@名前` になります (プリザンターの表を持つモジュールでは列名なので `@ClassA` のようになります)。
  値はフィールドの値のまま渡ります (パラメータの型の設定は使いません)。数値と真偽はそのまま、日付と日時は日時 (`yyyy-MM-ddTHH:mm:ss`)、時刻は `HH:mm:ss` の文字です。値の無いパラメータは渡せません (プリザンターがエラーにします)
- 結果は、拡張 SQL が返す最初の表の最初の行です。出力のパラメータには同じ名前の列の値が入ります。実行の結果 (戻り値) と、方向が戻り値のパラメータは、先頭の列の値です (行が無ければ空)。更新の件数は分かりません
- 書き込みとして扱い、失敗してもやり直しません。拡張 SQL が無い・API から使えない・パラメータが足りない・SQL のエラーは、プリザンターがどれも同じ応答を返すので、
  `WriteResultUnknown` のエラーになります (メッセージに考えられる理由が入ります)。実行されたかどうかはプリザンター側で確かめてください
- 拡張 SQL がしたことは、保存がその後で失敗しても戻りません

## プリザンターのログインを使うシングルサインオン

プリザンターにログインしているブラウザなら、アプリのログイン画面を出さずに同じ人としてアプリに入れるようにする部品です。
コネクターは、ブラウザが持つプリザンターの Cookie で本人を確かめるだけです。ログインの画面・Cookie の発行・利用者の表との突き合わせはアプリ (ホスト) が行います。

プリザンターに、ログイン中の本人を返す拡張 SQL (`ClbWhoAmI`。見本は [Source/Example/Pleasanter/ExtendedSqls/ClbWhoAmI.json](../Source/Example/Pleasanter/ExtendedSqls/ClbWhoAmI.json)) を置きます。

```csharp
var connection = PleasanterConnection.FromDataSources(SystemConfig.Instance.DataSources).First(e => e.Settings.Name == "Pleasanter");
var cookies = Request.Cookies.Select(e => new KeyValuePair<string, string>(e.Key, e.Value));
var result = await connection.VerifySessionAsync(cookies);
switch (result.Status)
{
    case PleasanterSessionStatus.Authenticated:     //result.Identity (TenantId / UserId / LoginId / Name) で利用者の行を引いてログインさせる
    case PleasanterSessionStatus.Unauthenticated:   //プリザンターでログインしていない
    case PleasanterSessionStatus.Failed:            //確かめられなかった (プリザンターに届かないなど)。result.Message はログ用
}
```

- プリザンターの認証の Cookie だけをプリザンターに送ります。API キーは送りません。Cookie はどこにも保存しません。1 回だけ送ります (やり直しません)
- 失敗しても例外を投げずに結果で返します
- ブラウザがプリザンターの Cookie をアプリにも送る必要があります。プリザンターとアプリを同じホスト名で動かします (ポートは違ってよい)
- **ログインのあとのデータの読み書きは連携用の利用者のままです。** 利用者本人のプリザンターの権限では読み書きしません。利用者ごとの権限は、モジュールの権限設定で決めます

組み込みの見本 (待ち画面・確かめ直し・ログアウト) は Example にあります ([Example.md](Example.md) の「SSO を有効にする」)。

### ログイン ID とパスワードを確かめる (別のホスト名のとき)

ホスト名が違ってブラウザの Cookie が届かないときは、アプリのログイン画面で受け取ったログイン ID とパスワードを、プリザンターに確かめてもらえます。
照合・ロックアウト・二段階認証はプリザンターが行います。本人を返す拡張 SQL は上と同じ `ClbWhoAmI` を使います。

```csharp
var result = await connection.VerifyCredentialsAsync(loginId, password, code);   //code は最初は null
switch (result.Status)
{
    case PleasanterCredentialStatus.Authenticated:     //result.Identity で利用者の行を引いてログインさせる
    case PleasanterCredentialStatus.CodeRequired:      //認証コードを受け取って、同じログイン ID・パスワードと一緒にもう一度呼ぶ
    case PleasanterCredentialStatus.Unauthenticated:   //プリザンターが認めなかった
    case PleasanterCredentialStatus.Failed:            //確かめられなかった。result.Message はログ用
}
```

- ログイン ID・パスワード・認証コードをプリザンターのログインの口に送ります。API キーは送りません。1 回だけ送ります (やり直しません)。パスワードと認証コードは保存せず、結果にも入れません
- プリザンターが認めたら、そのセッションで本人を問い合わせ、セッションはすぐにログアウトします。`result.Identity` はプリザンターが解決した本人です
- 失敗しても例外を投げずに結果で返します
- プリザンターがその場でパスワードの変更・認証アプリの登録を求めたときは `Unauthenticated` です
- 失敗はプリザンターのロックアウトの回数にも数えられます。総当たりを止める回数の制限は呼ぶ側で付けます
- プリザンターのログイン画面が使う口を呼びます (公開の API ではありません)。プリザンターの版を上げたら確かめ直してください
- プリザンターとの間は https にします

組み込みの見本は Example にあります ([Example.md](Example.md) の「プリザンターの ID とパスワードでログインする」)。

## エラー

コネクターの失敗は `PleasanterException` で、`Kind` で種類が分かります。`StatusCode` に HTTP のステータス、`ApiStatusCode` にプリザンターの応答の StatusCode が入ります。API キーや接続文字列はメッセージに入りません。

| Kind | 内容 |
|---|---|
| `Authentication` | API キーが違う |
| `Forbidden` | 連携用の利用者に権限が無い |
| `NotFound` | サイト・レコードが無い |
| `InvalidRequest` | 入力・プリザンターの検証のエラー、`MaxRows` の超過 |
| `NotSupported` | 設定の誤り・コネクターが扱えない操作 (下の「制限」)・表にできないサイト (Wiki・フォルダ・サイト統合など) |
| `ServiceUnavailable` | プリザンター側・通信の障害、要求の回数の上限 |
| `ServiceUnavailable` (TLS でつながらない) | サーバーの証明書を信頼できずに TLS でつながらない (自己署名の証明書で `CertificateThumbprint` が無い・拇印が違う。上の「自己署名の証明書のとき」)。TLS のバージョンが合わない・相手が TLS でないときも同じ形です。どれも何も送らずに 1 回で失敗し (読み出しでもやり直しません)、メッセージで `CertificateThumbprint` を案内します。原因は `InnerException` に入ります |
| `ServiceUnavailable` (つながらず何も送られなかった) | プリザンターにつながらなかった (名前を解決できない・接続を拒まれた・プロキシを通れない)。要求はまだ送られていないので、書き込みでも `WriteResultUnknown` にはしません。メッセージは `Could not connect to Pleasanter, so nothing was sent.` で、原因は `InnerException` に入ります (読み出しは下のとおりやり直します) |
| `WriteResultUnknown` | 書き込みを送ったが、実行されたかどうかが分からない |
| `Unknown` | 上のどれにも当たらない応答 |

読み出しは一時的な失敗 (混雑・障害・通信の失敗) を時間を置いて 3 回までやり直します。書き込みはやり直しません。

## 制限

### プリザンターの仕様によるもの

- プリザンターの API に集計は無いので、集計はコネクターがレコードを読んで行います (`MaxRows` まで)
- プリザンターの API は、エディタにも一覧にも出していない拡張の項目の値を返しません。その項目は列になりません
- 期限付きテーブルの残作業量 (`RemainingWorkValue`) は、プリザンターのフィルタに書けないため、条件はコネクターが読んだレコードで判定します

### コネクターがまだ対応していないもの

- 画像の項目・ロック・プロセス
- 添付ファイルの名前の変更・並べ替え・プレビュー
- 利用者・組織の名前の表示 (ID のまま)
- Wiki・フォルダ・ダッシュボード・サイト統合のサイト
- 利用者本人の API キーでの接続
- サーバースクリプトの呼び出し

### いまの作りによるもの

- 保存はレコード 1 件ごとに確定し、ロールバックしません (上の「保存」)
- 楽観ロックは先に確かめるだけで、確かめてから書くまでの間の更新は防げません
- ExecuteSqlField の SQL 文・QueryField などの SQL を直接書く機能は使えません (ExecuteSqlField は拡張 SQL の呼び出しだけ)
- コメントは読むと JSON の文字で、書くと 1 件足すだけです (上の「コメント」)
- 添付ファイルの中身は保存の要求に入ります (大きさの上限はアプリの設定次第。上の「添付ファイル」)
- 選択肢はメタ情報の更新のときに取り込むだけです。画面の候補は Enum の定義から出します
- サイトの定義はメタ情報のファイルから読みます。プリザンターでサイトの設定を変えたら、デザイナでメタ情報を更新してデプロイしてください
- 列どうしの比較・JSON の列のノードでの検索・意味検索のようなフィールド独自の検索条件は使えません
- コネクターが絞る・並べる・集計するときに読むレコードの件数は `MaxRows` までです
- コネクターが並べるときの空欄・文字の扱いは、プリザンターの並びと違うことがあります
- SQL Server・MySQL のプリザンターでは、文字の比較 (大文字・小文字など) の結果が上に書いたものと違うことがあります (確かめていません)

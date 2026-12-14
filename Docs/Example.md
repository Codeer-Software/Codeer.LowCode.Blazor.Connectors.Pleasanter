# サンプルアプリ (Source/Example) を手元で動かす

`Source/Example` は、コネクターを組み込んだ Web アプリ (Cookie 認証のテンプレート) と、そのためのプリザンターの準備のスクリプトです。
プリザンターに作ったサンプルのサイト (取引先・案件・作業・請求書・請求明細) につないで、一覧・検索・詳細・保存と、プリザンターのログインを使うシングルサインオン (SSO) を試せます。
請求書の画像や PDF を AI で読み取って登録する画面と、作業をまとめて更新する画面もあります。

| フォルダ | 内容 |
|---|---|
| `LowCodeApp.Server` / `LowCodeApp.Client` / `LowCodeApp.Client.Shared` | Web アプリ。コネクターの組み込みは `LowCodeApp.Server/Infrastructure/DataService.cs` の 2 行。SSO は `LowCodeApp.Server/Sso`・`Controllers/AccountController.cs`・`LowCodeApp.Client/wwwroot/index.html` と `sso-login.html` |
| `Design` | サンプルのデザイン (取引先・案件・作業・作業の一括更新・請求書・取引先別の案件金額・AI アシスタント・ユーザー・ユーザーの管理) |
| `Data/main.sql` | ログインするユーザーの表と、最初のユーザー (admin / admin。管理者) |
| `Data/setup-pleasanter.ps1` | プリザンターにサンプルのサイトとデータを作るスクリプト |
| `Data/invoice-samples` | 請求書の AI 取込で使う見本の請求書 (PNG / PDF。会社・住所・口座は架空) と、それを作るスクリプト |
| `Pleasanter/ExtendedSqls/ClbWhoAmI.json` | SSO のためにプリザンターに置く拡張 SQL |
| `Tests/sso` | SSO の結合テスト (Playwright。実物のプリザンターにブラウザでログインする) |

.NET 10 の SDK と PowerShell 7 が要ります。Elaphos のライセンスを登録したマシンで動かします。
サイトの作成のスクリプトは、プリザンター 1.5.9.1 で確かめています。以下のパス・ポートは例です。変えるときは、それぞれの設定を同じ値にそろえます。

## 1. プリザンターを準備する

### サンプルのサイトを作る

テナントの管理者など、最上位にサイトを作れる利用者の API キーを用意します (プリザンターの「API の設定」で作る)。
キーは 1 行だけのファイルに置き、リポジトリの外に置きます。

```
pwsh Source/Example/Data/setup-pleasanter.ps1 -Url http://localhost:59803/ -ApiKeyFile C:\secrets\pleasanter-api-key.txt
```

最上位に 5 つのサイトができ、架空のデータが入ります。

| サイト | 種類 | 項目 |
|---|---|---|
| `CLB見本_取引先` | 記録テーブル | 会社名・業種 (選択肢)・電話番号・備考 (5 件) |
| `CLB見本_案件` | 記録テーブル | 案件名・取引先 (取引先へのリンク)・区分 (選択肢)・状況・金額・受注日・確認済・メモ・資料 (添付) (12 件) |
| `CLB見本_作業` | 期限付きテーブル | 作業名・案件 (案件へのリンク)・担当者 (選択肢)・状況・開始・完了・作業量・進捗率 (20 件) |
| `CLB見本_請求書` | 記録テーブル | 件名・請求書番号・請求元 (選択肢)・担当者 (選択肢)・状態・請求日・支払期限・小計・消費税・合計・備考 (2 件) |
| `CLB見本_請求明細` | 記録テーブル | 品名・請求書 (請求書へのリンク)・数量・単位・単価・金額 (5 件) |

終わりに、接続文字列に書く値が出ます。

```
Sites=Customers:215,Projects:216,Tasks:217,Invoices:18825,InvoiceLines:18826
```

- サイトには「サイト名」`CLB見本_Customers` / `CLB見本_Projects` / `CLB見本_Tasks` / `CLB見本_Invoices` / `CLB見本_InvoiceLines` が付きます
- サイトは 2 つの組 (取引先・案件・作業 / 請求書・請求明細) に分かれていて、組ごとに、同じサイト名のサイトが無ければ作ります。既にある組は作らずに、既存のサイトの ID を出します (前の版のスクリプトで作った 3 つのサイトがあれば、請求書の組だけが足されます)
- 作っている途中で失敗したときは、その実行で作ったサイトを消してから止まります (もう一度実行すれば済みます)
- 作り直すときは `-Recreate` を付けます。5 つのサイトを全部 (中のレコードごと) 消してから作ります。サイト ID は変わるので、接続文字列の `Sites` も直します
- `-ApiKeyFile` の代わりに `-ApiKey` でキーを渡すこともできます (コマンドの履歴に残ります)

### 拡張 SQL を置く (SSO を使うとき)

`Source/Example/Pleasanter/ExtendedSqls/ClbWhoAmI.json` を、プリザンターの `App_Data/Parameters/ExtendedSqls/` にコピーして、プリザンターを再起動します。
ログイン中の本人 (テナント・利用者の ID・ログイン ID・名前) を返すだけの SQL です。呼んだ人自身の情報だけが返ります (このアプリは、ブラウザでログインした利用者の Cookie で呼びます)。

## 2. デザイナの設定を作る

`Source/Example/Design/designer.settings.Development.json` を作ります (リポジトリには入れません)。`Sites` は手順 1 で出た値にします。

```json
{
  "ConnectionStrings": {
    "Main": "Data Source=C:/Codeer.LowCode.Blazor.Local/Data/pleasanter_example.db;",
    "Pleasanter": "Provider=Pleasanter;Url=http://localhost:59803/;ApiKey=<API キー>;Sites=Customers:215,Projects:216,Tasks:217,Invoices:18825,InvoiceLines:18826"
  },
  "CurrentDeployInfoName": "local",
  "DeployInfo": {
    "local": {
      "DeployMethod": "FileSystem",
      "AppName": "App",
      "Directory": "C:/Codeer.LowCode.Blazor.Local/Designs/Pleasanter"
    }
  }
}
```

デザイナはプリザンターの表の定義を `Design/ServerFiles/pleasanter.Pleasanter.metadata.json` から読みます (プリザンターには取りに行きません)。
このファイルはサンプルのサイトから書き出したものです。手順 1 でサイトを作り直した・サイト ID が違うとき・プリザンターで項目や選択肢を変えたときは、
デザイナで Tools > プリザンターのメタ情報を更新 を実行してファイルを書き直します。このときは接続文字列の `ApiKey` に本物のキーが要ります (定義をファイルから読むだけなら要りません)。

接続文字列に API キーを書くので、このファイルはリポジトリの外に出さないでください (`.gitignore` に入れてあります)。

## 3. ログインするユーザーの DB を作る

`C:\Codeer.LowCode.Blazor.Local\Data` のフォルダを作ってから、デザイナをビルドして (WPF なので VS の MSBuild)、`sql` コマンドで `Data/main.sql` を流します。

```
LowCodeApp.Designer.exe sql Source/Example/Design --datasource Main --file Source/Example/Data/main.sql --out sql-result.json
```

`app_users` の `is_admin` が 1 のユーザーだけがユーザーの管理を使えます。この列が無い前の版の `main.sql` で作った DB は、作り直すか列を足します (`hash` / `salt` の既定値 `''` も足すと、パスワードを持たないユーザーを画面から作れます)。

## 4. デザインを送る

デザイナで `Source/Example/Design/app.clprj` を開き、デプロイします。`C:\Codeer.LowCode.Blazor.Local\Designs\Pleasanter\App.zip` ができます。
アプリの `appsettings.Development.json` の `DesignFileDirectory` がこのフォルダを指しています。

## 5. アプリを起動する

プリザンターの接続文字列は `appsettings` に書かず、環境変数で渡します (PowerShell の例。`Sites` は手順 1 で出た値)。

```
$key = (Get-Content -Raw C:\secrets\pleasanter-api-key.txt).Trim()
$env:ConnectionStrings__Pleasanter = "Provider=Pleasanter;Url=http://localhost:59803/;ApiKey=$key;Sites=Customers:215,Projects:216,Tasks:217,Invoices:18825,InvoiceLines:18826"
dotnet run --project Source/Example/LowCodeApp.Server --launch-profile http
```

`http://localhost:5085` を開き、admin / admin でログインします。

- データの読み書きは、接続文字列の API キーの利用者で行います。利用者ごとの読み書きの制限は Elaphos のモジュールの権限で決めます
- DB とデザインの置き場所は `LowCodeApp.Server/appsettings.Development.json` (`ConnectionStrings:Main`・`DesignFileDirectory`) です。環境変数 `ConnectionStrings__Main`・`DesignFileDirectory` でも上書きできます

## SSO を有効にする

プリザンターにログインしているブラウザなら、Elaphos のログイン画面を出さずに同じ人として入れるようにします。

1. 手順 1 の拡張 SQL を置きます
2. ログインさせる人を、Elaphos のユーザー (`app_users`) に登録します。admin でログインして「ユーザー」の画面で行を作り、メールの欄 (外部ログイン名の列 `email`) にプリザンターのログイン ID を入れます。
   パスワードは空でかまいません (空のユーザーは ID / パスワードでは入れず、SSO だけで入ります)。
   登録の無い人がプリザンターでログインすると、待ち画面に「このアプリの利用者として登録されていません」と出ます
3. `PleasanterSso` を設定してアプリを起動します (環境変数の例。手順 5 のプリザンターの接続文字列も渡します)。
   `TenantId` は入れるプリザンターのテナントの ID です (プリザンターの DB の `Tenants` 表で確かめます。手元のプリザンター 1.5.9.1 の最初のテナントは 1)

```
$env:PleasanterSso__Enabled = "true"
$env:PleasanterSso__TenantId = "1"
$env:PleasanterSso__LoginUrl = "http://localhost:59803/users/login"
$env:PleasanterSso__LogoutUrl = "http://localhost:59803/users/logout"
dotnet run --project Source/Example/LowCodeApp.Server --launch-profile http
```

| 設定 | 内容 |
|---|---|
| `Enabled` | SSO を使うか (既定 `false` = ID / パスワードのログイン画面) |
| `DataSourceName` | 本人を問い合わせるプリザンターのデータソースの名前。問い合わせ先はその接続文字列の `Url`。空なら最初のプリザンターのデータソース |
| `TenantId` | 入れるプリザンターのテナントの ID (必須)。別のテナントの人は入れません。未設定なら誰も SSO では入れません (ログに警告が出ます) |
| `LoginUrl` | ブラウザで開くプリザンターのログイン画面の URL |
| `LogoutUrl` | ブラウザで開くプリザンターのログアウトの URL。空なら待ち画面に「プリザンターからもログアウトする」を出さない |
| `AutoProvisionUser` | 登録の無い人の行を作るか (既定 `false`)。プリザンターのログイン ID をログイン名にした行を作ります。作れるのは、ユーザーモジュールのログインアカウント契約の外部ログイン名が空かログイン名と同じ設計だけです。このサンプルのように別の列 (`email`) の設計では `true` でも作らず、登録の無い人として扱います (作る行には外部ログイン名が入らず、次のログインで引けないため) |
| `RevalidateSeconds` | Elaphos のセッションをプリザンターに確かめ直す間隔 (秒。既定 60) |
| `TimeoutSeconds` | 本人の問い合わせのタイムアウト (秒。既定 5)。データの読み書きのタイムアウトは接続文字列の `TimeoutSeconds` |

動き:

- ログインしていないブラウザで Elaphos を開くと、Elaphos のサーバーがブラウザのプリザンターの Cookie をプリザンター (拡張 SQL `ClbWhoAmI`) に送って本人を確かめます。ログイン済みならそのまま入れます
- 本人のテナントが `TenantId` と違う人は、登録の無い人と同じに待ち画面に「登録されていません」と出て入れません (監査ログは拒否 `tenant_mismatch`)
- プリザンターでログインしていなければ、Elaphos の待ち画面 (`sso-login.html`) が出ます。「プリザンターでログイン」でプリザンターのログイン画面が別のタブで開き、ログインが済むと Elaphos に戻ります
- 入ったあとも `RevalidateSeconds` ごとにプリザンターに確かめ直し、プリザンターでログアウトしていれば Elaphos からもサインアウトします (API は 401。プリザンターに届かないときは 503)
- Elaphos のログアウトは Elaphos からだけ抜けて待ち画面に戻ります。プリザンターからも抜けるときは待ち画面の「プリザンターからもログアウトする」
- ID / パスワードのログインも使えます (`/login.html` を開く。`AllowPasswordLogin` が `true` のとき)
- ログインしていないブラウザの `api/account/current_user` は、テンプレートと同じく 200 と空の Id を返します (`index.html` は空の Id を未ログインとして扱います)

条件:

- ブラウザがプリザンターの Cookie を Elaphos にも送ること。同じホスト名で動かします (ポートは違ってよい)。Cookie のパス・ドメインの設定によっては届きません
- Elaphos の認証 Cookie の名前は `.CLB.Auth` にしてあります (テンプレートの既定の `.AspNetCore.Cookies` はプリザンターの Cookie と同じ名前で、同じホストでは上書きし合うため)

結合テストは [Tests/sso/README.md](../Source/Example/Tests/sso/README.md) にあります。

## AI アシスタントを使う

サイドバーの「AI アシスタント」は、プリザンターの MCP サーバーのツールを AI に渡して、取引先・案件・作業を会話で読み書きする画面です (AIChatField。Agent は `PleasanterMcp`)。

1. プリザンターの `Implem.Pleasanter/App_Data/Parameters/McpServer.json` の `Enabled` を `true` にして、プリザンターを起動し直します (`ReadOnlyMode` を `true` にすると、読むだけになります)
2. Azure OpenAI の設定を渡してアプリを起動します (環境変数の例)

```
$env:AISettings__OpenAIEndPoint = "<エンドポイント>"
$env:AISettings__OpenAIKey = "<キー>"
$env:AISettings__ChatModel = "<モデル名>"
```

- つなぐ先は、プリザンターのデータソースの接続文字列の `Url` に `mcp` を付けた URL です。認証も同じ接続文字列の API キーです (設定を別に持ちません)
- AI が読み書きできる範囲は、その API キーの利用者のプリザンターでの権限で決まります。アプリのモジュールの権限は通りません (コネクターを通らず、プリザンターの MCP サーバーを直接呼ぶため)
- 組み込みは `LowCodeApp.Server/Extras/PleasanterMcpAgent.cs` と `Extras/AIChatAgentTable.cs` の `PleasanterMcp` です。サイト ID と項目の意味は `Design/Resources/PleasanterMcp/sites.md` に書いてあり、AI への指示に入ります。サイトを作り直した・項目を変えたときは、この文書も直します
- プリザンター 1.5.9.1 と Azure OpenAI で確かめています

## 請求書を AI で読み取って登録する

サイドバーの「請求書の AI 取込」は、請求書の画像 (PNG / JPG) か PDF を AI が読み取って、項目と明細に値を入れる画面です (AITextAnalyzerField)。
内容を確かめて「プリザンターに登録」を押すと、プリザンターの「請求書」に 1 件、「請求明細」に明細の行の数だけ、まとめて登録されます。
見本の請求書は `Source/Example/Data/invoice-samples` にあります (レイアウトの違う 4 通)。

1. Azure OpenAI の設定を渡してアプリを起動します (「AI アシスタントを使う」と同じ `AISettings`)。モデルは画像と PDF を受け取れるものにします
2. 「請求書の AI 取込」を開き、ファイルのボタンで見本の請求書を選びます。十数秒で項目と明細が入ります
3. 明細を直すと、金額・小計・消費税・合計が計算し直されます。「プリザンターに登録」で保存します

- 画面はモジュール `Invoice` の詳細の画面そのものです。保存は普通の保存で、明細は一覧のフィールド (`Lines`。行のモジュールは `InvoiceLine`) として一緒に書かれます (SQL もスクリプトでの書き込みもありません)
- 書き込みは 1 件ずつです (プリザンターの API にまとめての書き込みは無く、途中で失敗しても、書けた分は残ります)
- 文字の読み取りは、Azure Document Intelligence (`AISettings` の `DocumentAnalysisEndPoint` / `DocumentAnalysisKey`) を設定していればそれを使い、設定していなければ Azure OpenAI に画像・PDF を渡して書き起こさせます。
  後者は `LowCodeApp.Server/Extras/VisionOcrTextAnalyzeApi.cs` と `OpenAIVisionOcr.cs` です (Extras の受け口の前に置いたこのサンプルの実装)
- 読み取りの指示 (請求元と宛先の区別・日付の形・明細の取り方) は、フィールド `Analyzer` の `Remarks` です。読み違いを直すときは、まずここを直します
- 請求元と担当者の候補は、SelectField の `Candidates` に書いてあります (AI の読み取りは `Candidates` と突き合わせます)。プリザンターで選択肢を変えたら、ここも直します
- サイドバーの「請求書」は、登録した請求書の一覧です。請求書を消すと、その明細も一緒に消えます (`Lines` の `DeleteTogether`)
- プリザンター 1.5.9.1 と Azure OpenAI で確かめています (Document Intelligence は確かめていません)

## 作業をまとめて更新する

サイドバーの「作業の一括更新」は、作業を選んで、状況・担当者・完了日をまとめて変える画面です。

- 行のチェックで作業を選び、「選んだ作業を完了にする」「完了日を 1 週間延ばす」「担当者を…に変える」で、選んだ行にまとめて値を入れます。行の中の値を直接直すこともできます
- 「保存」を押すと、変えた作業だけがプリザンターに書き込まれます (1 件ずつ。変えていない行は書きません)
- 画面はテーブルを持たないモジュール `TaskBulk` で、作業の一覧のフィールドとボタンのスクリプト (`TaskBulk.mod.cs`) だけです。行の選択は、作業のモジュールの DB に結ばないフィールド `IsSelected` です

## モジュール

| モジュール | 表 | 内容 |
|---|---|---|
| `Customer` (取引先) | `Customers` | 一覧・検索 (会社名・業種)・詳細。業種は Enum `業種` の SelectField。詳細にその取引先の案件の一覧 |
| `Project` (案件) | `Projects` | 一覧 (受注日の降順・50 件ずつ)・検索 (案件名・取引先名・区分・状況・金額の範囲・受注日の範囲)・詳細。取引先は LinkField (選択のダイアログ)。状況はプリザンターでは数値の項目で、Enum `案件状況` (値が数字) の SelectField で名前を見せる。作成日時は表示だけ。詳細でその案件の作業を一覧で足す・直す・消す。資料 (添付の項目 `AttachmentsA`) はプリザンターの添付のフィールドで、詳細でファイルを足す・消す・ダウンロードし、一覧ではファイル名だけ |
| `WorkTask` (作業) | `Tasks` | 一覧 (10 件ずつ)・検索 (作業名・案件・担当者・開始の範囲)・詳細。期限付きテーブルの開始・完了・作業量・進捗率。残作業量はプリザンターが計算するので表示だけ。状況は Enum `作業状況` (値が数字。プリザンターの期限付きテーブルの既定の状況) の SelectField |
| `TaskBulk` (作業の一括更新) | — | 作業を選んでまとめて変える画面 (上の「作業をまとめて更新する」) |
| `Invoice` (請求書) | `Invoices` | 一覧 (請求日の降順)・検索 (請求元・状態・件名)・詳細。詳細は AI の読み取りと明細の一覧つき (上の「請求書を AI で読み取って登録する」) |
| `InvoiceLine` (請求明細) | `InvoiceLines` | 請求書の明細の行 (請求書の詳細の一覧の中で使う) |
| `ProjectPivot` (案件の自由集計) | — | 見ている人が行・列・値を変えられるクロス集計。設定 (行 = 取引先・列 = 状況・値 = 金額の合計と件数) を設計に持ち、`CanCustomize` をオンにしている。スクリプトなし |
| `AmountByCustomer` (取引先別の案件金額) | — | 案件の金額を取引先 × 区分で合計するクロス集計 (CrossTabField とスクリプト)。プリザンターに集計の API は無いので、コネクターが案件を全部読んで集計します |
| `AppUser` (ユーザー) | `app_users` (Main) | ログイン中のユーザー (`CurrentUser`) を読むモジュール。読めるのは自分の行だけ (行の読み取り条件 `Id = CurrentUser.Id`)。画面からは作成・更新・削除しない |
| `UserAdmin` (ユーザーの管理) | `app_users` (Main) | サイドバーの「ユーザー」。ユーザーの一覧・作成・更新・削除・パスワードの設定。管理者 (`is_admin`) だけが読み書きでき、ほかの人にはサイドバーにも出ない |
| `Assistant` (AI アシスタント) | — | プリザンターの MCP サーバーを使う AI のチャット (上の「AI アシスタントを使う」) |
| `Home` | — | ログイン後の最初の画面 |

- 取引先・案件・作業は UpdatedTime の楽観ロック付きです (画面を開いたあとにプリザンターで更新されると、保存が止まります)
- 状況・担当者などの選択肢は、メタ情報のファイルの選択肢を Enum に写したものです。プリザンターで選択肢を変えたときは、メタ情報を更新して Enum を直します
- 添付のダウンロードは `LowCodeApp.Server/Controllers/PleasanterAttachmentsController.cs` です (ログインが要る・そのレコードのその項目のファイルだけ返す)。
  画面のフィールドは `LowCodeApp.Client.Shared` が参照する `Codeer.LowCode.Blazor.Connectors.Pleasanter` で、`AppInfoService` と `Program.cs` の `PleasanterFieldsInitializer.Initialize()` で読み込みます。
  前の版のスクリプトで作った案件のサイトには資料の項目がありません。プリザンターでサイトのエディタに添付の項目 (`AttachmentsA`) を足してから、デザイナでメタ情報を更新してください

# テスト環境 (実物のプリザンター) の作り方

何も無い Windows の PC に、検証用のプリザンターを立て、このリポジトリの「実物を相手にしたテスト」を通すまでの手順です。
前任者の環境・記憶は使えない前提で、このリポジトリのコード・文書と、プリザンターのソース (タグ `Pleasanter_1.5.9.1`) で確かめたことだけを書いています。
確かめていないことは「未確認」、画面の操作で文言が分からないところは「担当者に画面で確かめてもらう」と書いています。

## Claude Code で進めるとき

この文書を読んだ Claude Code は、担当者と会話しながら次のように進めてください。

- 上の手順から順に進める。各手順の「確かめ方」が通ってから次の手順へ進む
- 各手順は「担当者に聞くこと」→「担当者が画面でやること」→「Claude Code がやること」→「確かめ方」の順に読む。聞くことを聞き終えるまで、コマンドを実行しない
- 画面の操作で分からないところは、担当者に「いま画面に見えている文言・ボタン」を聞いてから案内する。推測で設定を進めない
- サーバー (PostgreSQL・プリザンター・Example の Web アプリ) を起動する前・止める前に、担当者に断る
- **秘密 (API キー・DB のパスワード) の値を聞かない・表示しない・ファイルから読み上げない。** 担当者に自分で入力してもらう (下の「4. 接続情報の置き方」)。担当者が会話に貼ろうとしたら止める
- このリポジトリのコード・csproj・設定は変えない。プリザンターの clone で変えてよいのは、この文書に書いたファイルだけ
- うまくいかなかったら、「6. つまずく所」を先に見る

## 1. この環境で動くようになるもの

| テスト | プリザンター | 件数の目安 (前回すべて成功した数) | かかる時間 | 備考 |
|---|---|---|---|---|
| `.Test` の偽物のテスト (`Live/` 以外) | 要らない | 322 件 (2026-12-05) | 数秒 | 環境を作る前から動く |
| `.DesignerTest` (デザイナの GUI テスト) | 要らない | 5 件 (2026-12-05) | 未計測 (1 回の起動の上限は 120 秒) | Visual Studio の MSBuild でビルドし、CLB のライセンスを登録したマシンで動かす。プリザンターのサーバーは使わない (CLAUDE.md の「GUI テスト」) |
| `.Test` の `Live/` (実物を相手にしたテスト) | **要る** | 131 件 (2026-12-05) | 10 分あまり | **この文書の主な目的。** 接続情報が無ければ全部 Ignore になる |
| Example の SSO の結合テスト (`Source/Example/Tests/sso`) | **要る** | 11 件 (2026-11-19。その後は流していない) | 数分 (未計測) | Example の Web アプリ・サンプルのサイトの代わりに要るのは、拡張 SQL `ClbWhoAmI`・TOTP を登録した利用者・CLB のユーザーの登録 |
| Example を画面で動かす | **要る** | 自動テストなし | — | サンプルのサイトを `setup-pleasanter.ps1` で作る ([Example.md](Example.md)) |

環境が無くても動くテスト (偽物・DesignerTest) は、この文書の手順の前に通しておくと、ビルドの問題とプリザンターの問題を分けられます。

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.Pleasanter.slnx -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.Pleasanter.Test --no-build --filter "FullyQualifiedName!~.Live."
```

## 2. 要るもの

| もの | 内容 |
|---|---|
| Windows | `.Designer`・`.DesignerTest`・Example のデザイナが WPF のため。`Live/` だけなら .NET 8 SDK で動く |
| .NET 8 SDK | このリポジトリのライブラリとテスト |
| .NET 10 SDK | プリザンター本体 (`Implem.Pleasanter` と `Implem.CodeDefiner` は `net10.0`。プリザンターのリポの `global.json` は SDK `10.0.100`・`rollForward: latestFeature`) と Example の Web アプリ |
| Node.js (npm) | プリザンターのビルドで、`Implem.PleasanterFrontend` が `npm install` と画面の部品のビルドを走らせる (プリザンターの csproj で確認)。要る版は未確認 |
| Git | プリザンターの clone |
| PostgreSQL | 検証専用のもの (業務のデータを入れない)。要る版は未確認 (参考: プリザンターのリポの `docker-compose.yml` は `postgres:15` を使っている)。下の注意も読む |
| プリザンター | https://github.com/Implem/Implem.Pleasanter のタグ `Pleasanter_1.5.9.1` (このコネクターを確かめた版) |
| Visual Studio 2022 (.NET デスクトップ開発) | DesignerTest と Example のデザイナを動かすときだけ |
| PowerShell 7 | Example のサンプルのサイトを作るとき (`setup-pleasanter.ps1` は `#Requires -Version 7.0`) |
| Python + Playwright | SSO の結合テストのときだけ (`pip install playwright` → `playwright install chromium`)。TOTP の秘密鍵を DB から読ませるなら `psql` も |

**PostgreSQL についての注意 (未確認)。** 前任者は手元の PostgreSQL ではなく、別の所 (クラウドの PostgreSQL) の DB を使っていて、プリザンターの clone で次の 2 つを変えていました。

- `Implem.Pleasanter/App_Data/Parameters/Rds.json` の `Provider` を `Local` から `Azure` に
- `Rds/Implem.PostgreSql/PostgreSqlDefinitionSetting.cs` の `schemaName` を `null` から `"public"` に

プリザンターの `Implem.CodeDefiner` は、`Provider` が `Local` のときだけ DB とロール (`Implem.Pleasanter_Owner` / `Implem.Pleasanter_User`) を作ります (`Configurator.cs` で確認)。手元の PostgreSQL ではこれが要るので、`Provider` は既定の `Local` のままにします。
**手元の PostgreSQL で `schemaName` が既定 (`null`) のままで足りるかは未確認です。** 手順 3-5・3-7 で表やスキーマのエラーが出たら、この 2 つを疑ってください (直す前に担当者に相談する)。

### 担当者が先に決めること

- プリザンターを clone する場所 (このリポジトリの外。例: `C:\GitHub\Implem.Pleasanter`)
- PostgreSQL のポート (既定 5432) と、3 つのパスワード: PostgreSQL の管理者 (`postgres`)・プリザンターのロール `Implem.Pleasanter_Owner`・`Implem.Pleasanter_User` (後の 2 つは CodeDefiner がこの値で作る。新しく決めてよい)
- API キーを置くファイルの場所 (リポジトリの外。例: `<ユーザーのフォルダ>\secrets\pleasanter-api-key.txt`)
- どこまでやるか: `Live/` だけか、Example の画面・SSO の結合テストまでか

## 3. 構築の手順

### 3-1. 道具をそろえる

**担当者に聞くこと**
- .NET 8 / .NET 10 の SDK・Node.js・Git・PowerShell 7 は入っているか。入れてよいか (入れるのは担当者)
- Visual Studio 2022 と CLB のライセンスはあるか (DesignerTest・Example のデザイナを動かすか)

**担当者が画面でやること**
- 足りないものを入れる

**Claude Code がやること**
- 入っている版を確かめる: `dotnet --list-sdks`・`node --version`・`npm --version`・`git --version`・`pwsh --version`

**確かめ方**
- `dotnet --list-sdks` に 8.0.x と 10.0.1xx 以降が出る。`node` / `npm` / `git` / `pwsh` が版を返す

### 3-2. PostgreSQL を用意する

**担当者に聞くこと**
- PostgreSQL はもう入っているか。入っているなら、業務のデータの無い検証専用のものか
- どのポートで動かすか (既定 5432)。サービスとして起動しているか

**担当者が画面でやること**
- 入っていなければ入れる (インストーラで管理者 `postgres` のパスワードを決める。パスワードは会話に書かない)

**Claude Code がやること**
- ポートが待ち受けているかだけ確かめる: `Test-NetConnection localhost -Port <ポート>` (DB には接続しない)

**確かめ方**
- `TcpTestSucceeded : True`

### 3-3. プリザンターを取ってくる

**担当者に聞くこと**
- clone する場所 (「2. 要るもの」の「担当者が先に決めること」)

**Claude Code がやること**

```powershell
git clone https://github.com/Implem/Implem.Pleasanter.git <clone する場所>
cd <clone する場所>
git checkout Pleasanter_1.5.9.1
```

- タグを checkout するので detached HEAD になります。この clone からコミット・push はしません

**確かめ方**
- `git describe --tags` が `Pleasanter_1.5.9.1` を返す
- `Implem.Pleasanter/App_Data/Parameters/Rds.json` の `Dbms` が `PostgreSQL`、`Provider` が `Local` (この 2 つの項目だけ見る)

### 3-4. DB の接続文字列を渡す

プリザンターは DB の接続文字列を `Rds.json` から読み、**`Rds.json` の値が空のときだけ**環境変数 `Implem.Pleasanter_Rds_PostgreSQL_SaConnectionString` / `..._OwnerConnectionString` / `..._UserConnectionString` を読みます
(`Implem.DefinitionAccessor/Initializer.cs` で確認)。タグの `Rds.json` には公式のひな形の値が入っているので、そのままでは環境変数が効きません。
パスワードをファイルに書かないため、`Rds.json` の 3 つを空にして、値は担当者がユーザーの環境変数に入れます。

**担当者に聞くこと**
- 「担当者が先に決めること」のポートとパスワードが手元にあるか (値は聞かない)

**Claude Code がやること**
- `Rds.json` の `SaConnectionString`・`OwnerConnectionString`・`UserConnectionString` の値を空の文字 (`""`) にする。ほかの項目は変えない。ファイルの中身を会話に表示しない
- 担当者に、自分の PowerShell の窓で次を実行してもらう (`<...>` は担当者が自分で入れる。Claude Code は実行しない・値を見ない)。ポートが 5432 なら `Port=...;` は省いてよい

```powershell
[Environment]::SetEnvironmentVariable('Implem.Pleasanter_Rds_PostgreSQL_SaConnectionString', 'Server=localhost;Port=<ポート>;Database=postgres;UID=postgres;PWD=<postgres のパスワード>', 'User')
[Environment]::SetEnvironmentVariable('Implem.Pleasanter_Rds_PostgreSQL_OwnerConnectionString', 'Server=localhost;Port=<ポート>;Database=#ServiceName#;UID=#ServiceName#_Owner;PWD=<Owner のパスワード>', 'User')
[Environment]::SetEnvironmentVariable('Implem.Pleasanter_Rds_PostgreSQL_UserConnectionString', 'Server=localhost;Port=<ポート>;Database=#ServiceName#;UID=#ServiceName#_User;PWD=<User のパスワード>', 'User')
```

- 形はタグの `Rds.json` のひな形と同じです。`#ServiceName#` はプリザンターが `Service.json` の `Name` (`Implem.Pleasanter`) に置き換えます (環境変数の値にも効く)。DB 名は `Implem.Pleasanter`、ロールは `Implem.Pleasanter_Owner` / `Implem.Pleasanter_User` になります
- ユーザーの環境変数は、すでに動いているプロセス (Claude Code 自身とそのシェル) には届きません。Claude Code が後でプリザンターを動かすときは、コマンドの中で読み込みます (3-5・3-7)

**確かめ方**
- 値を表示せずに、3 つが入っていることだけ確かめる:

```powershell
'Sa','Owner','User' | ForEach-Object { $n = "Implem.Pleasanter_Rds_PostgreSQL_${_}ConnectionString"; "$n : " + [bool][Environment]::GetEnvironmentVariable($n, 'User') }
```

  3 行とも `True`

### 3-5. DB を作る (CodeDefiner)

**担当者に聞くこと**
- DB `Implem.Pleasanter` を作ってよいか (同じ名前の DB がすでにあれば、それは何か)

**Claude Code がやること**
- PowerShell で実行する (Git Bash は `/y` をパスに変えてしまう)。プリザンターの clone の `Implem.CodeDefiner` のフォルダで:

```powershell
'Sa','Owner','User' | ForEach-Object { $n = "Implem.Pleasanter_Rds_PostgreSQL_${_}ConnectionString"; Set-Item "env:$n" ([Environment]::GetEnvironmentVariable($n, 'User')) }
cd <clone する場所>/Implem.CodeDefiner
dotnet run -- _rds /y
```

- `_rds` は DB の構成だけ (`rds` はソースの生成もするので使わない)。`/y` は途中の Yes/No の問いを飛ばす (付けないと入力待ちで止まる)
- `/l` (言語)・`/z` (タイムゾーン) は付けない。付けると `Service.json` が書き換わる。前任者の clone の `Service.json` はタグのまま (言語 `en`・タイムゾーン `UTC` の既定) で、テストはその状態で通っている
- `/s`・`/r` (パスワードを `Rds.json` に書き込む) は付けない

**確かめ方**
- 出力の最後に、DB の構成が終わった旨の成功のメッセージが出て、エラー (`UnhandledException`・`[..] ...` の DB のエラー) が無い。ログは `Implem.CodeDefiner/logs/` にも残る
- 失敗したら、メッセージを担当者と読む (接続文字列の値は表示しない)。スキーマの話なら上の「PostgreSQL についての注意」

### 3-6. 拡張 SQL を置く

`Live/LiveExtendedSqlTest` と Example の SSO は、プリザンターの拡張 SQL を使います。置き場所は `Implem.Pleasanter/App_Data/Parameters/ExtendedSqls/` です。

**Claude Code がやること**
- `ClbWhoAmI.json`: このリポジトリの `Source/Example/Pleasanter/ExtendedSqls/ClbWhoAmI.json` をそのままコピーする
- `ClbConnectorTestEcho.json`: リポジトリに入っていないので、次の内容で作る

```json
{
    "Name": "ClbConnectorTestEcho",
    "Api": true,
    "CommandText": "SELECT CAST(@Text AS text) AS \"Text\", CAST(@Number AS numeric) + 1 AS \"NumberPlusOne\", @ipU AS \"UserId\";"
}
```

- どちらも PostgreSQL の SQL です (列名の `"..."`・`CAST(... AS text)`)。プリザンターは起動時に読むので、起動の後に置いたら再起動する

**確かめ方**
- 2 つのファイルがある。動くかは 3-9 で確かめる

### 3-7. プリザンターを起動して初期設定をする

**担当者に聞くこと**
- プリザンターを起動してよいか。Claude Code のバックグラウンドで動かすか、担当者の PowerShell の窓で動かすか (止めやすいのは担当者の窓)
- ポート 59803 が空いているか (テストの既定の接続先が `http://localhost:59803/`)

**Claude Code がやること**
- 起動のコマンド (担当者の窓で動かすなら、これを渡して実行してもらう。最初はフロントエンドの npm のビルドがあるので時間がかかる):

```powershell
'Sa','Owner','User' | ForEach-Object { $n = "Implem.Pleasanter_Rds_PostgreSQL_${_}ConnectionString"; Set-Item "env:$n" ([Environment]::GetEnvironmentVariable($n, 'User')) }
cd <clone する場所>
dotnet run --project Implem.Pleasanter/Implem.Pleasanter.csproj --launch-profile Implem.Pleasanter.NetCore
```

- 起動プロファイル `Implem.Pleasanter.NetCore` は `http://localhost:59803/` で待ち受け、`ASPNETCORE_ENVIRONMENT=Development` です

**担当者が画面でやること**
- ブラウザで `http://localhost:59803/` を開き、初期の管理者 `Administrator` でログインする。初期のパスワードはプリザンターの `Service.json` の `DefaultPassword` の値 (プリザンターの公式の手順にある既定値)
- 求められたらパスワードを変える (タグの `Service.json` は `WithoutChangeDefaultPassword: false`)。新しいパスワードは会話に書かない
- 言語・タイムゾーンなどの利用者の設定は変えない (前任者が変えたかは記録が無い。未確認)

**確かめ方**
- `(Invoke-WebRequest http://localhost:59803/users/login -UseBasicParsing).StatusCode` が 200
- 担当者がログインでき、トップの画面が見えている

### 3-8. API キーを作り、ファイルに置く

`Live/` のテストは最上位にサイトを作り (`api/items/0/createsite`) 最後に消す (`deletesite`) ので、**最上位にサイトを作れる利用者 (テナントの管理者)** の API キーが要ります。
初期の `Administrator` で足りるはずですが、前任者がどの利用者のキーを使ったかは記録がありません (未確認)。

**担当者に聞くこと**
- どの利用者のキーにするか (迷えば `Administrator`)
- キーを置くファイルのパス (リポジトリの外)

**担当者が画面でやること**
- その利用者でログインし、「API の設定」でキーを作る (このメニューの場所と文言は担当者に画面で確かめてもらう)
- キーをメモ帳などで 1 行だけのファイルに保存する。会話には貼らない

**Claude Code がやること**
- ファイルがあって空でないことだけ確かめる (中身は読まない): `(Get-Item <キーのファイル>).Length -gt 0`
- そのパスがこのリポジトリの中でないことを確かめる

**確かめ方**
- `True` が返り、パスがリポジトリの外

### 3-9. API と拡張 SQL が動くことを確かめる

**Claude Code がやること**
- キーを表示せずに API を 1 回呼び、状態だけ出す (利用者の一覧の API。応答の中身は出さない):

```powershell
$key = (Get-Content -Raw <キーのファイル>).Trim()
$body = @{ ApiVersion = 1.1; ApiKey = $key } | ConvertTo-Json
$r = Invoke-RestMethod -Method Post -Uri http://localhost:59803/api/users/get -ContentType 'application/json; charset=utf-8' -Body $body
"StatusCode: $($r.StatusCode)"
```

- 拡張 SQL を 1 回呼ぶ (テストと同じ `api/extended/sql`):

```powershell
$key = (Get-Content -Raw <キーのファイル>).Trim()
$body = @{ ApiVersion = 1.1; ApiKey = $key; Name = 'ClbConnectorTestEcho'; Params = @{ Text = 'abc'; Number = 1 } } | ConvertTo-Json
$r = Invoke-WebRequest -Method Post -Uri http://localhost:59803/api/extended/sql -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -MaximumRedirection 0 -SkipHttpErrorCheck
"HTTP $($r.StatusCode)"
```

**確かめ方**
- 1 つ目が `StatusCode: 200`
- 2 つ目が `HTTP 200`。HTTP 302 (エラー画面へのリダイレクト) なら、拡張 SQL が読まれていない・`Api` が true でない・SQL のエラーのどれか (プリザンターは区別せずに 302 を返す)。置いてから再起動したかを見直す

### 3-10. `Live/` のテストを流す

**担当者に聞くこと**
- 10 分あまりかかり、その間テスト用のサイトがプリザンターにできては消えること。流してよいか

**Claude Code がやること**

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.Pleasanter.slnx -m:1
PLEASANTER_TEST_APIKEY_FILE=<キーのファイルのパス> dotnet test Codeer.LowCode.Blazor.Connectors.Pleasanter.Test --no-build
```

- 接続先がプリザンターの既定 (`http://localhost:59803/`) でなければ `PLEASANTER_TEST_URL` も渡す
- `Live/` だけを流すなら `--filter "FullyQualifiedName~.Live."`。**`Live/` のテストは 1 つだけ選んでも、最初に準備 (`LiveFixture`) がサイト 4 つと 230 行ほどを作るので数分かかります**

**確かめ方**
- 全体で 453 件ほど成功・失敗 0・**スキップ 0** (2026-12-05 の結果。テストを足していれば増える)
- スキップがあれば理由を見る: `PLEASANTER_TEST_APIKEY_FILE ... is not set` なら接続情報が渡っていない。`The extended SQL '...' is not usable` なら拡張 SQL (3-6・3-9)

ここまでで `Live/` の環境はできています。Example・SSO を使わないなら、5 へ進みます。

### 3-11. (Example を動かすとき) サンプルのサイトを作る

**担当者に聞くこと**
- Example を画面で動かすか・SSO の結合テストまで流すか

**Claude Code がやること**
- [Example.md](Example.md) の「1. プリザンターを準備する」〜「5. アプリを起動する」のとおり。サイトは次のスクリプトが作る (キーはファイルで渡す):

```
pwsh Source/Example/Data/setup-pleasanter.ps1 -Url http://localhost:59803/ -ApiKeyFile <キーのファイルのパス>
```

- 終わりに出る `Sites=Customers:<ID>,Projects:<ID>,Tasks:<ID>,Invoices:<ID>,InvoiceLines:<ID>` を、デザイナの設定と Web アプリの接続文字列に使う。サイト ID はリポジトリのメタ情報のファイル (`Design/ServerFiles/pleasanter.Pleasanter.metadata.json`) を書き出した環境のものとは違ってよい (コネクターは接続文字列の `Sites` の ID を使う)。
  項目や選択肢が違えば、デザイナで Tools > プリザンターのメタ情報を更新 を実行する (ファイルが書き換わるので、コミットするかは担当者が決める)
- デザイナの設定 `Source/Example/Design/designer.settings.Development.json` (`.gitignore` 済み) は API キーを含むので、担当者に作ってもらう (ひな形は 4)

**確かめ方**
- スクリプトが `Sites=...` を出して終わる。プリザンターの画面に `CLB見本_取引先`・`CLB見本_案件`・`CLB見本_作業` が見える
- Example の Web アプリ (`http://localhost:5085`) に admin / admin で入り、取引先の一覧が出る

### 3-12. (SSO の結合テストを流すとき) TOTP の利用者を用意する

SSO の結合テスト (`Source/Example/Tests/sso/sso_e2e.py`) は、プリザンターに パスワード + TOTP でログインする利用者を使い、「TOTP が済んでいなければ入れない」ことも確かめます。
前任者はプリザンターの `Security.json` の `SecondaryAuthentication` を `Mode: DefaultEnable`・`NotificationType: Totp` に変えていました (タグの既定は `None`・`Mail`)。`Live/` には要りません。

**担当者に聞くこと**
- 二要素認証を有効にしてよいか (有効にすると、`Administrator` を含む全部の利用者のログインに TOTP が要る。3-8 の API キーを先に作っておく)
- テストに使う利用者 (既定は `Administrator`。テストの環境変数 `SSO_LOGIN` で変えられる) と、TOTP の認証アプリを持っているか

**Claude Code がやること**
- `Implem.Pleasanter/App_Data/Parameters/Security.json` の `SecondaryAuthentication` の `Mode` を `DefaultEnable`、`NotificationType` を `Totp` にする (ほかは変えない)。担当者に断ってからプリザンターを再起動する
- Example の Web アプリを SSO を有効にして起動する ([Example.md](Example.md) の「SSO を有効にする」。`PleasanterSso__TenantId` は最初のテナントなら `1`)

**担当者が画面でやること**
- その利用者でプリザンターにログインし、TOTP を登録する (画面の流れは担当者に確かめてもらう。未確認)
- CLB の admin で「ユーザー」の画面に行を作り、メールの欄 (外部ログイン名) にその利用者のプリザンターのログイン ID を入れる。管理者 (`is_admin`) にはしない
- テストに渡す TOTP の秘密鍵 (Base32) を用意する。登録の画面で秘密鍵の文字が見えるかは未確認。見えなければ、テストは `SSO_DB_*` で DB から `Users.SecretKey` を `psql` で読む (README の方法)

**Claude Code がやること (続き)**
- テストの実行のコマンドを担当者に渡し、担当者の窓で `SSO_PASSWORD`・`SSO_TOTP_SECRET` (または `SSO_DB_*`) を入れて実行してもらう (秘密は Claude Code の環境に入れない)。
  Example を `--launch-profile http` で動かしたなら `SSO_CLB_URL=http://localhost:5085` も要る (テストの既定は `https://localhost:7137`)

**確かめ方**
- `python sso_e2e.py` の終了コードが 0。`SSO_CLB_WRONG_TENANT_URL` を渡さなければ `wrong_tenant_rejected` は SKIP (テナント違いの CLB をもう 1 つ起動するときだけ確かめる)

### テストと Example が前提にするもの (コードから拾った一覧)

**プリザンターのパラメータ (`Implem.Pleasanter/App_Data/Parameters/`)**

| ファイル | 項目 | 値 | 使うもの | 理由 |
|---|---|---|---|---|
| `Rds.json` | `Dbms` / `Provider` | `PostgreSQL` / `Local` (タグの既定) | 全部 | 拡張 SQL が PostgreSQL の SQL。手元の DB を CodeDefiner に作らせる |
| `Rds.json` | 3 つの `...ConnectionString` | 空 (値は環境変数) | 全部 | 秘密をファイルに置かない |
| `Api.json` | `Enabled` / `PageSize` | `true` / `200` (タグの既定) | `Live/` | API を使う。`Live/LiveReadTest` は 205 行のサイトで 1 回の上限 (200 行) を超えるページを確かめる |
| `General.json` | `MinTime` | `1900/1/1` (タグの既定) | `Live/` | 日付を空にする書き込み (`EmptyDate` = 1899-12-30) は MinTime より前の値で効く (CLAUDE.md の「設定」) |
| `Service.json` | `TimeZoneDefault` / `DefaultLanguage` | `UTC` / `en` (タグの既定・前任者も変えていない) | `Live/` | 変えた環境で通るかは未確認 |
| `Security.json` | `SecondaryAuthentication` の `Mode` / `NotificationType` | `DefaultEnable` / `Totp` | SSO の結合テストだけ | TOTP 未完了では入れないことを確かめる。`Live/` は既定 (`None`) でよい |
| `ExtendedSqls/ClbConnectorTestEcho.json` | — | 上の 3-6 | `Live/LiveExtendedSqlTest` | 引数と出力・`@ipU` (API キーの利用者) を確かめる。無ければ 2 件 Ignore |
| `ExtendedSqls/ClbWhoAmI.json` | — | リポジトリのファイル | `Live/LiveExtendedSqlTest`・Example の SSO | 本人 (TenantId / UserId / LoginId / Name) を返す。無ければ `Live/` の 1 件 Ignore・SSO は動かない |

**API キーの利用者**

- 最上位にサイトを作り・消せること (`api/items/0/createsite`・`deletesite`)。`Live/` は親のサイト・フォルダを使わない
- `Live/` は最初に作った行の作成者をその利用者の ID とみなし、ユーザーの選択肢の列の `Own`・拡張 SQL の `@ipU` と突き合わせる

**`Live/` が作るサイト (テストが作って最後に消す。手で作るものは無い)**

| サイト名 (`<日時>` は `yyyyMMddHHmmss`) | 種類 | 項目 | 行 |
|---|---|---|---|
| `CLBコネクタテスト_顧客_<日時>` | 記録テーブル | Title・ClassA (コード)・ClassB (ランク・選択肢)・ClassC (担当・`[[Users]]`)・NumA・NumB (`Nullable`)・DateA (`Ymd`)・DateB (`Ymdhms`)・CheckA・DescriptionA・Status | 8 |
| `CLBコネクタテスト_注文_<日時>` | 記録テーブル | Title・ClassA (顧客へのリンク)・ClassB・NumA・DateA (`Ymd`) | 9 |
| `CLBコネクタテスト_作業_<日時>` | 期限付きテーブル | Title・StartTime・CompletionTime・WorkValue・ProgressRate・ClassA (顧客へのリンク)・NumA | 3 |
| `CLBコネクタテスト_大量_<日時>` | 記録テーブル | Title・NumA | 205 |
| `CLBコネクタテスト_添付_<日時>` (`Live/LiveAttachmentsTest` が作る) | 記録テーブル | Title・AttachmentsA・AttachmentsB | テストの中で作る |

細かい列の設定は `Source/Codeer.LowCode.Blazor.Connectors.Pleasanter.Test/Harness/TestDesign.cs` と `Live/LiveFixture.cs` が正本です。

**Example が前提にするサイト (`setup-pleasanter.ps1` が作る)**

| サイト (サイト名) | 種類 | 項目 |
|---|---|---|
| `CLB見本_取引先` (`CLB見本_Customers`) | 記録テーブル | Title (会社名)・ClassA (業種・選択肢)・ClassB (電話番号)・DescriptionA (備考) |
| `CLB見本_案件` (`CLB見本_Projects`) | 記録テーブル | Title (案件名)・ClassA (取引先へのリンク)・ClassB (区分・選択肢)・Status (状況)・NumA (金額)・DateA (受注日・`Ymd`)・CheckA (確認済)・DescriptionA (メモ)・AttachmentsA (資料) |
| `CLB見本_作業` (`CLB見本_Tasks`) | 期限付きテーブル | Title (作業名)・ClassA (案件へのリンク)・ClassB (担当者・選択肢)・Status・StartTime・CompletionTime・WorkValue・ProgressRate |

**Example の SSO の結合テストが前提にするもの** (`Source/Example/Tests/sso/README.md`)

- 拡張 SQL `ClbWhoAmI`・二要素認証 (TOTP) を登録した利用者・その利用者が CLB のユーザーに登録済み (外部ログイン名の列) で CLB の管理者でないこと・CLB の admin / admin で ID とパスワードのログインができること
- CLB は `PleasanterSso.Enabled = true`・`PleasanterSso.TenantId` = その利用者のテナント

**DesignerTest** はプリザンターを使いません (接続を受けてすぐ切るだけのポートと架空の API キーで動く)。

## 4. 接続情報の置き方

**秘密 (API キー・DB のパスワード) は担当者が自分で入力します。Claude Code は値を聞かない・表示しない・ファイルを読み上げない。** 担当者にも会話に貼らせません。
Claude Code が確かめてよいのは「ファイルがある・空でない」「環境変数が入っている (True / False)」だけです。

### 環境変数

| 名前 | 使うもの | 値 | 秘密 |
|---|---|---|---|
| `PLEASANTER_TEST_URL` | `Live/` | プリザンターの URL。既定 `http://localhost:59803/` | いいえ |
| `PLEASANTER_TEST_APIKEY_FILE` | `Live/` | API キーを 1 行だけ書いたファイルのパス (こちらを使う) | パスは秘密ではない |
| `PLEASANTER_TEST_APIKEY` | `Live/` | API キーそのもの (`..._FILE` が無いときに読む)。シェルの履歴に残るので使わない | はい |
| `Implem.Pleasanter_Rds_PostgreSQL_SaConnectionString` | プリザンター・CodeDefiner | `Server=localhost;Port=<ポート>;Database=postgres;UID=postgres;PWD=<...>` | はい |
| `Implem.Pleasanter_Rds_PostgreSQL_OwnerConnectionString` | 同上 | `Server=localhost;Port=<ポート>;Database=#ServiceName#;UID=#ServiceName#_Owner;PWD=<...>` | はい |
| `Implem.Pleasanter_Rds_PostgreSQL_UserConnectionString` | 同上 | `Server=localhost;Port=<ポート>;Database=#ServiceName#;UID=#ServiceName#_User;PWD=<...>` | はい |
| `ConnectionStrings__Pleasanter` | Example の Web アプリ | `Provider=Pleasanter;Url=http://localhost:59803/;ApiKey=<...>;Sites=Customers:<ID>,Projects:<ID>,Tasks:<ID>,Invoices:<ID>,InvoiceLines:<ID>` | はい (API キーを含む) |
| `PleasanterSso__Enabled` / `__TenantId` / `__LoginUrl` / `__LogoutUrl` | Example の SSO | [Example.md](Example.md) の「SSO を有効にする」 | いいえ |
| `SSO_PASSWORD` / `SSO_TOTP_SECRET` | SSO の結合テスト | 利用者のパスワード / TOTP の秘密鍵 (Base32) | はい |
| `SSO_LOGIN` / `SSO_PLE_URL` / `SSO_CLB_URL` / `SSO_CLB_ADMIN_LOGIN` / `SSO_CLB_ADMIN_PASSWORD` / `SSO_CLB_WRONG_TENANT_URL` / `SSO_HEADED` | 同上 | 既定と意味は `Source/Example/Tests/sso/README.md` | CLB の管理者のパスワードを変えたなら秘密 |
| `SSO_DB_HOST` / `_PORT` / `_NAME` / `_USER` / `_PASSWORD` / `SSO_DB_SSLMODE` | 同上 (TOTP の秘密鍵を DB から読むとき) | `SSO_DB_SSLMODE` は README に無いがスクリプトが読む (既定 `require`) | `_PASSWORD` は秘密 |

Example の Web アプリの接続文字列は、Example.md のとおり担当者の窓でキーのファイルから組み立てます (値を画面に出さない):

```powershell
$key = (Get-Content -Raw <キーのファイルのパス>).Trim()
$env:ConnectionStrings__Pleasanter = "Provider=Pleasanter;Url=http://localhost:59803/;ApiKey=$key;Sites=Customers:<ID>,Projects:<ID>,Tasks:<ID>,Invoices:<ID>,InvoiceLines:<ID>"
```

### Git 管理外のファイル

| ファイル | 中身 | 置き場所 |
|---|---|---|
| API キーのファイル | API キー 1 行だけ | リポジトリの外 (例: `<ユーザーのフォルダ>\secrets\pleasanter-api-key.txt`) |
| `Source/Example/Design/designer.settings.Development.json` | Example のデザイナの接続文字列 (API キーを含む)・配置先 | このリポジトリの中だが `.gitignore` 済み。ひな形は下と [Example.md](Example.md) の「2. デザイナの設定を作る」 |
| プリザンターの clone の `Rds.json` | 接続文字列は空にしておく (値は環境変数) | プリザンターの clone (このリポジトリの外) |

```json
{
  "ConnectionStrings": {
    "Main": "Data Source=<SQLite のファイルのパス>;",
    "Pleasanter": "Provider=Pleasanter;Url=http://localhost:59803/;ApiKey=<API キー>;Sites=Customers:<ID>,Projects:<ID>,Tasks:<ID>,Invoices:<ID>,InvoiceLines:<ID>"
  },
  "CurrentDeployInfoName": "local",
  "DeployInfo": {
    "local": {
      "DeployMethod": "FileSystem",
      "AppName": "App",
      "Directory": "<デザインの配置先のフォルダ>"
    }
  }
}
```

- `<API キー>` は担当者が自分で書き入れる。メタ情報をファイルから読むだけなら本物のキーは要らない (Tools > プリザンターのメタ情報を更新 のときだけ要る)
- 配置先のフォルダは Example の `LowCodeApp.Server/appsettings.Development.json` の `DesignFileDirectory` と同じにする

## 5. テストの流し方と結果・後片付け

### 流し方と期待する結果

| テスト | コマンド | 期待する結果 |
|---|---|---|
| 偽物 + `Live/` | 3-10 のコマンド | 453 件ほど成功・失敗 0・スキップ 0 (10 分あまり) |
| 偽物だけ | `dotnet test Codeer.LowCode.Blazor.Connectors.Pleasanter.Test --no-build --filter "FullyQualifiedName!~.Live."` | 322 件ほど成功 (数秒) |
| DesignerTest | CLAUDE.md の「GUI テスト」 | 5 件成功。動いている間はマウス・キーボードに触らない |
| SSO の結合テスト | 3-12 | 終了コード 0 (11 件。テナント違いの CLB が無ければ 1 件 SKIP) |

### 流した後に環境に残るもの

- `Live/` が作ったサイト (`CLBコネクタテスト_...`) は最後に消える。テストが途中で止まる・準備の途中で落ちると残ることがある (消せなかったときは出力に `Could not delete the test site <ID>` が出る)。残ったら、担当者に画面で `CLBコネクタテスト_` で始まるサイトを探して消してもらう
- `Live/LiveAttachmentsTest` の添付のファイルは、そのサイトと一緒に消える
- Example のサンプルのサイト (`CLB見本_...`) は残る (Example で使うため)。作り直すときは `setup-pleasanter.ps1 -Recreate` (サイト ID が変わる)
- プリザンターの DB `Implem.Pleasanter`・ロール `Implem.Pleasanter_Owner` / `Implem.Pleasanter_User`・利用者・API キーは残る (次に流すときも使う)

### 止め方・片付け方

- プリザンター: 担当者の窓で動かしているなら Ctrl+C。Claude Code のバックグラウンドで動かしているなら、担当者に断ってからそのタスクを止める
- Example の Web アプリも同じ
- PostgreSQL は止めなくてよい (止めるかは担当者が決める)
- 環境ごと要らなくなったら: 担当者が PostgreSQL の DB `Implem.Pleasanter` とロール 2 つを消し、ユーザーの環境変数 3 つ (`Implem.Pleasanter_Rds_PostgreSQL_...`) と API キーのファイルを消す

## 6. つまずく所

- **環境変数を入れたのにプリザンターが DB につながらない**: `Rds.json` の接続文字列が空でない (空のときだけ環境変数を読む)。または、ユーザーの環境変数を入れる前から動いているシェルで起動した (3-5・3-7 のように、コマンドの中でユーザーの環境変数を読み込む)
- **CodeDefiner が止まる・引数の誤りになる**: `/y` が無くて Yes/No の入力待ち。または Git Bash で実行して `/y` などがパスに変えられた (PowerShell で実行する)
- **`rds` を実行した**: ソースの生成もする。DB だけなら `_rds`
- **`/l`・`/z` を付けた**: `Service.json` の言語・タイムゾーンが書き換わる。その状態でテストが通るかは未確認
- **表・スキーマのエラー**: 上の「PostgreSQL についての注意」(`schemaName`・`Provider`)。前任者の変更は手元の PostgreSQL 用ではない
- **プリザンターのビルドで npm のエラー**: Node.js が無い・版が合わない (要る版は未確認)
- **`Live/` が全部スキップ**: `PLEASANTER_TEST_APIKEY_FILE` が渡っていない (`dotnet test` と同じコマンドの中で渡す)
- **`Live/` の準備で `createsite` が失敗**: API キーの利用者が最上位にサイトを作れない (テナントの管理者のキーにする)。`Api.json` の `Enabled`
- **`LiveExtendedSqlTest` がスキップ**: 拡張 SQL のファイルが無い・置いた後に再起動していない・`"Api": true` が無い。プリザンターはどれも 302 で返すので区別できない
- **`Live/` のテストを 1 つだけ流しても数分かかる**: 準備 (`LiveFixture`) がいつもサイト 4 つと 230 行ほどを作るため
- **SSO のテストが CLB につながらない**: テストの既定の CLB は `https://localhost:7137`。Example.md の `--launch-profile http` で起動したら `SSO_CLB_URL=http://localhost:5085`
- **SSO のテストの `psql` が SSL のエラー**: スクリプトは `SSO_DB_SSLMODE` が無ければ `require`。手元の PostgreSQL が SSL なしなら `SSO_DB_SSLMODE=disable`
- **二要素認証を有効にしたら管理者で入れない**: `DefaultEnable` は全部の利用者に TOTP を求める。API キー・サイトの準備を先に済ませる
- **CLB からも勝手にログアウトする**: プリザンターのログアウトは同じホスト (localhost) の Cookie を消すので、CLB の Cookie も消える (CLAUDE.md の「Example で実物を相手に確かめたこと」)
- **サンプルのサイトのスクリプトが何も作らない**: 同じサイト名のサイトがすでにある (既存のサイトの ID を出して終わる)。作り直すなら `-Recreate`
- **プリザンターの clone に `git status` の差分がある**: `Rds.json` (と SSO なら `Security.json`・`ExtendedSqls/`) を変えたため。この clone からはコミット・push しない

## 7. 守ること

- **公開リポジトリです。** 実在の接続先 (URL・ホスト名)・利用者・API キー・パスワード・レコードの内容を、このリポジトリのコード・文書・コミット・テストの出力に入れない。例は `localhost` と `<...>` の伏せ字で書く
- 秘密は担当者が自分で入力する。Claude Code は値を聞かない・表示しない・ファイルを読み上げない。ログ・会話に出たら担当者に知らせて、キーを作り直してもらう
- **業務のデータのあるプリザンター・DB を使わない。** テストはサイトを作って消す (`deletesite`)。検証専用のプリザンターと PostgreSQL だけで流す
- テストで作ったサイトは消す。既存のサイトとそのレコードは触らない
- プリザンターの clone は読むためと動かすためのもの。この文書に書いたファイル以外は変えない・コミットしない
- 実物で確かめていないことを「確認済み」と書かない。この文書の「未確認」を確かめたら、この文書と CLAUDE.md を直す

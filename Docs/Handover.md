# 引き継ぎ

Codeer.LowCode.Blazor.Connectors.Pleasanter の作業を引き継ぐ人が、最初に読む文書です (2026-12-07 時点)。

## これは何か

Codeer.LowCode.Blazor (CLB) のモジュールを、プリザンター (Implem.Pleasanter) のサイト (記録テーブル・期限付きテーブル) に結び付けるコネクターです。
プリザンターの API を、連携用の利用者の API キーで呼びます。パッケージは 3 つです。

| パッケージ | 内容 |
|---|---|
| `Codeer.LowCode.Blazor.Connectors.Pleasanter.Server` | コネクター本体 (本体の `IDataSourceConnector` の実装)・添付のダウンロード・SSO のための本人の確認 |
| `Codeer.LowCode.Blazor.Connectors.Pleasanter` | 画面のフィールド (プリザンターの添付のフィールド) |
| `Codeer.LowCode.Blazor.Connectors.Pleasanter.Designer` | デザイナへの組み込み (メニュー「Tools > プリザンターのメタ情報を更新」・デザインチェック・AI 用の仕様) |

同じシリーズのコネクター (FileMaker・NetSuite・kintone・M365 など) の中で最初に作りが固まったもので、ほかのコネクターの手本として参照されています。

## いまの状態

**nuget.org に公開済みで、自動テストは偽物と実物 (手元で起動したプリザンター) の両方で全部通っています。**

| 項目 | 状態 |
|---|---|
| 公開済みの版 | `.Server` 0.1.1・`.Designer` 0.1.1・画面のフィールド 0.1.0 (2026-12-05 公開。画面のフィールドは 0.1.1 で変えていないので 0.1.0 のまま) |
| 参照している CLB の本体 | `Codeer.LowCode.Blazor` 1.3.76 |
| `.Test` (偽物のプリザンター) | 322 件成功 (2026-12-05) |
| `.Test` の `Live/` (実物のプリザンター 1.5.9.1・PostgreSQL) | 131 件成功 (2026-12-05。偽物と合わせて 453 件・スキップ 0) |
| `.DesignerTest` (デザイナの GUI テスト) | 5 件成功 (2026-12-05) |
| Example の SSO の結合テスト (`Source/Example/Tests/sso`) | 11 件成功 (2026-11-19。その後の載せ替えの後は流していない) |
| Example を画面で確かめたこと | 2026-11-16〜11-20 に一覧・検索・保存・集計・添付・SSO を実物で確認。2026-12-01 の載せ替え (本体のコネクターの口へ) の後は自動テストだけ |

実物で確かめたこと・確かめていないことの一覧は [CLAUDE.md](../CLAUDE.md) の末尾「確認済み・未確認・未実装」にあります。

## 準備

- Visual Studio 2022 (.NET デスクトップ開発。`.Designer`・`.DesignerTest`・Example のデザイナが WPF のため)
- .NET 8 SDK (ライブラリとテスト) と .NET 10 SDK (Example の Web アプリ・プリザンター本体)
- 参照するパッケージ (`Codeer.LowCode.Blazor` 1.3.76・`Codeer.LowCode.Blazor.DbAccess` 0.2.7・Extras など) はすべて nuget.org から取れます。リポジトリに NuGet.config は無く、手元のフィードは要りません
- デザイナの GUI テストと Example のデザイナは、CLB のライセンスを登録したマシンで動かします

### 手元に置くリポジトリ

| リポジトリ | 要るとき |
|---|---|
| このリポジトリ | いつも。偽物のテストまでは、これだけでビルドとテストができます (ほかのリポジトリのコードは参照していません) |
| プリザンター https://github.com/Implem/Implem.Pleasanter (タグ `Pleasanter_1.5.9.1`) | 実物を相手にしたテスト (`Live/`)・Example・SSO を動かすとき。検索条件の扱いを調べるときのソースとしても読みます (`Implem.Pleasanter/Libraries/Settings/View.cs` の `SetColumnsWhere` 以降) |
| マニュアル https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual | 本体がコネクターに渡すものの約束が [データソースのコネクターを作る](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual/blob/main/JP/user_code/data_source_connector.md) にあります (Web で読めるので、取ってこなくても構いません) |
| FileMaker 版 https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.FileMaker | 作りの手本 (プロジェクトの分け方・Example・Designer の結線はこれに揃えてあります) |
| CLB の本体 `Codeer.LowCode.Blazor` (社内のリポジトリ。公開していません) | 無くても作業できます。マニュアルに書いていない細かい所を確かめたいときだけ (本体の `DataIO/Connectors/` のコメントが正本) |
| Plesanter.CLB https://github.com/Codeer-Software/Plesanter.CLB | 要りません。Example の SSO の元になった試作です |

### ビルドとテスト (偽物だけ)

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.Pleasanter.slnx -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.Pleasanter.Test --no-build --filter "FullyQualifiedName!~.Live."
```

数秒で終わり、プリザンターは要りません (接続情報が無ければ `Live/` は Ignore になるので、フィルタを付けなくても通ります)。
WPF のプロジェクトは dotnet CLI ではなく Visual Studio の MSBuild でビルドします。コマンドは [CLAUDE.md](../CLAUDE.md) の「ビルド・テスト」と「GUI テスト」にあります。

### 実物を相手にしたテスト (`Live/`) の環境を作る

前任者は、プリザンター 1.5.9.1 を手元でソースから動かし (`http://localhost:59803/`)、DB は検証用の PostgreSQL にしていました。同じ環境を作る手順です。

1. **PostgreSQL を用意する**。業務のデータの無い検証専用のものにします (テストがサイトを作って消します)
2. **プリザンターを取ってくる**。`git clone https://github.com/Implem/Implem.Pleasanter.git` → `git checkout Pleasanter_1.5.9.1`
3. **DB の接続文字列を渡す**。`Implem.Pleasanter/App_Data/Parameters/Rds.json` の `Dbms` は既定で `PostgreSQL` です。
   接続文字列はファイルに書かず、環境変数 `Implem.Pleasanter_Rds_PostgreSQL_SaConnectionString` / `..._OwnerConnectionString` / `..._UserConnectionString` で渡せます (プリザンターが `Rds.json` の値が空のときに読む名前)
4. **DB を作る**。同じ環境変数のまま `Implem.CodeDefiner` を `_rds` で実行します (プリザンターの公式の手順と同じ)
5. **拡張 SQL を置く**。`Implem.Pleasanter/App_Data/Parameters/ExtendedSqls/` に次の 2 つを置きます。無ければそのテスト (`Live/LiveExtendedSqlTest`) だけ Ignore になります
   - `ClbWhoAmI.json`: このリポジトリの `Source/Example/Pleasanter/ExtendedSqls/ClbWhoAmI.json` をそのままコピー
   - `ClbConnectorTestEcho.json`: リポジトリに入っていないので、次の内容で作ります

     ```json
     {
         "Name": "ClbConnectorTestEcho",
         "Api": true,
         "CommandText": "SELECT CAST(@Text AS text) AS \"Text\", CAST(@Number AS numeric) + 1 AS \"NumberPlusOne\", @ipU AS \"UserId\";"
     }
     ```

6. **ビルドして起動する**。`dotnet run --project Implem.Pleasanter/Implem.Pleasanter.csproj --launch-profile Implem.Pleasanter.NetCore` (`http://localhost:59803/` で待ち受けます)
7. **API キーを作る**。サイトを作れる利用者 (テナントの管理者) でログインし、「API の設定」でキーを作ります。キーは 1 行だけのファイルにして、リポジトリの外に置きます
8. **テストを流す**

   ```bash
   cd Source
   PLEASANTER_TEST_APIKEY_FILE=<キーのファイルのパス> dotnet test Codeer.LowCode.Blazor.Connectors.Pleasanter.Test --no-build
   ```

   10 分あまりかかります。接続先を変えるときは `PLEASANTER_TEST_URL`。テストは最上位に `CLBコネクタテスト_...` のサイトを作って最後に消します。途中で止めて残ったら、名前で探して手で消します

前任者の手元のプリザンターには、ほかに次の変更がありました。

- `Rds/Implem.PostgreSql/PostgreSqlDefinitionSetting.cs` の `schemaName` を `null` から `"public"` に、`Rds.json` の `Provider` を `Local` から `Azure` に変えていた (DB が Azure Database for PostgreSQL だったため)。
  手元の PostgreSQL で要るかは確かめていません。手順 4 か 6 で DB の定義のエラーが出たら、この 2 つを疑ってください
- `Security.json` の `SecondaryAuthentication` を `Mode: DefaultEnable`・`NotificationType: Totp` にしていた (二要素認証。Example の SSO の結合テストが「TOTP が済んでいなければ入れない」を確かめるため。`Live/` には要りません)
- `AiConnect.json`・`McpServer.json` (プリザンターの AI 機能の設定) も変えていましたが、コネクターは使いません

Example (サンプルの Web アプリとデザイン) を動かすときは、このプリザンターに [Example.md](Example.md) の手順でサンプルのサイトを作ります。
SSO の結合テストには、さらに検証用の利用者 (TOTP を登録したもの) が要ります ([Tests/sso/README.md](../Source/Example/Tests/sso/README.md))。

## 読む順

1. この文書
2. [README.md](../README.md) と [Pleasanter.md](Pleasanter.md) — 利用者から見た使い方と制限
3. [CLAUDE.md](../CLAUDE.md) — 設計の全部 (なぜそうしたか・実物で確かめたことと未確認の一覧)。Claude Code 用ですが、人が読む設計書でもあります
4. [TODO.md](TODO.md) — 残っている作業
5. [Example.md](Example.md) — サンプルの動かし方と SSO

`01_pleasanter_api_inventory.md`・`02_pleasanter_specification_draft.md` は、作り始める前の外部の調査資料です。提案であって決定ではありません (食い違う所は CLAUDE.md が正)。

## 知っておくこと

### 条件はプリザンターの View に写せるものだけ任せ、残りはメモリで評価する

プリザンターの API の検索条件 (View) に正確に写せる条件だけをプリザンターに任せ、写せない条件 (「以外」・「より大きい」・否定・リンク先の名前での並びなど) は広めの条件で全部読んで、メモリで絞ります。
集計もプリザンターに API が無いので、全部読んでメモリで行います。1 回に読む行が `MaxRows` (既定 10,000) を超えたらエラーにします (黙って切り捨てない)。
どの条件がどちらになるかは CLAUDE.md の表にあり、`Live/LiveDifferentialTest` が「View の道」と「メモリだけの道」の結果を実物で突き合わせています。条件の扱いを変えたら、このテストを実物で流してください。

### 実物で見つけたプリザンターの罠

否定のフィルタがサイトの設定次第で黙って無視される・レコードの URL が別のサイトの行でも通る・日付を空にするには null でなく `1899-12-30` を送る、など。CLAUDE.md の各節に理由つきで書いてあります。
「プリザンターの API はこう動くはず」と思ったら、CLAUDE.md で確かめてから直してください。

### ほかのコネクターが、このリポジトリの作りの写しを持っている

`QueryPlanner`・`QueryExecutor` (結合・集計) などは、後から作ったコネクターが写して使っています。共通のライブラリにはまだしていません (2026-12-05 に先送りと決めました)。
不具合を直したときは、同じ作りのほかのコネクターにも同じ不具合が無いかを確かめてください (2026-12-05 の 0.1.1 は、FileMaker・NetSuite 版と並べて同じ修正を入れたものです)。

### SSO はライブラリでなく Example にある

プリザンターのログインで CLB に入る SSO は、ライブラリは本人の確認 (`VerifySessionAsync`) だけで、Cookie の発行・確かめ直し・待ち画面は Example (ホスト) のコードです。利用者のアプリに組み込むときは Example を写します。

## 次にやること

急ぎのものはありません。くわしくは [TODO.md](TODO.md)。

1. **自分の PC で `Live/` を通す**。上の「実物を相手にしたテスト」の手順で環境を作り、全部通ることを確かめます (環境が作れたことの確認)
2. 未確認の項目を実物で潰す (CLAUDE.md の「未確認」と TODO.md の 3・4)
3. DB 直モード・SQL Server / MySQL のプリザンター対応 (TODO.md の 1・2) は検討だけの段階です。着手するかはプロダクトとして決めてから

## 守ること

- **公開リポジトリです。** API キー・パスワード・接続文字列・実在のサーバーのホスト名を、コード・テスト・文書・コミットに入れません。
  検証の接続情報はリポジトリの外 (キーのファイル・環境変数) に置き、テストの出力にも出しません。Example のデザイナの設定 (`designer.settings.Development.json`) は `.gitignore` に入っています
- テストで作ったサイトは消す。既存のサイトとそのレコードは触らない
- 実物で確かめていないことを「確認済み」と書かない
- モックのプロジェクトは作らない (実物のプリザンターで確かめる)
- CLB の本体・Extras は、それぞれのリポジトリで変えます (このリポジトリの都合で直接は変えません)
- 文書は日本語。会社名の表記は Codeer

## Claude Code で作業するとき

このリポジトリのフォルダで Claude Code を開けば、[CLAUDE.md](../CLAUDE.md) が自動で読み込まれ、設計・ビルドの手順・守ることが伝わります。準備は要りません。

- 最初の依頼は「`Docs/Handover.md` と `Docs/TODO.md` を読んで、現在地を教えて」で通じます
- 実物のテストを流させるときは、API キーのファイルのパスを渡します (キーの中身は渡さない・読ませない)
- 設計を変えた・実物で何かが分かったときは、CLAUDE.md も一緒に直させてください (次に開いたときの前提になります)
- 個人の設定 (`.claude/settings.local.json`・`CLAUDE.local.md`) は Git に入りません。チームで共有したい設定ができたら `.claude/settings.json` に置いてコミットします

#Requires -Version 7.0
<#
.SYNOPSIS
    サンプルアプリ (Source/Example) を、デモ用の設定 (プリザンターの接続・AI・SSO) で起動する。

.DESCRIPTION
    設定は環境変数でアプリに渡す (appsettings には書かない)。
      - プリザンターの接続文字列: デザイナの設定 (Design/designer.settings.Development.json) の ConnectionStrings:Pleasanter と同じもの
      - AI (請求書の AI 取込・AI アシスタント): Source/Example/ai-settings.local.json (Git 管理外) の 3 つの値。
        ファイルが無ければ、ひな形を作って止まる。環境変数 AISettings__OpenAIKey などを先に入れてあれば、ファイルは見ない
      - SSO: プリザンターにログインしているブラウザで、ログインの画面なしで入る。-NoSso で付けない

    先に setup-demo.ps1 を実行して、プリザンターを起動しておく。止めるときは Ctrl+C。

    リポジトリを取り直した後の最初の起動では、差分なしでビルドし直す (前のビルドの中間ファイルが残ったまま差分ビルドをすると、
    ブラウザが読む .wasm が 404 になることがあるため)。ビルドしたコミットを LowCodeApp.Server/obj に覚えておき、変わっていたらビルドし直す。

.PARAMETER Port
    アプリのポート (既定 5085)。プリザンターと同じホスト名 (localhost) で開く。

.PARAMETER TenantId
    SSO で受け入れるプリザンターのテナントの ID (既定 1)。

.PARAMETER NoSso
    SSO を付けない (ID とパスワードのログインだけ)。

.PARAMETER NoAi
    AI の設定が無くても起動する (AI 取込と AI アシスタントは使えない)。

.PARAMETER Rebuild
    差分なしでビルドし直してから起動する (画面が真っ白・.wasm が 404 のとき)。
#>
[CmdletBinding()]
param(
    [int] $Port = 5085,
    [int] $TenantId = 1,
    [switch] $NoSso,
    [switch] $NoAi,
    [switch] $Rebuild
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$exampleDirectory = Split-Path -Parent $PSScriptRoot
$settingsPath = Join-Path $exampleDirectory 'Design/designer.settings.Development.json'
$aiSettingsPath = Join-Path $exampleDirectory 'ai-settings.local.json'

if (-not (Test-Path $settingsPath)) { throw "デザイナの設定がありません: $settingsPath" }
$connectionString = [string](Get-Content -Raw $settingsPath | ConvertFrom-Json -AsHashtable).ConnectionStrings.Pleasanter
$url = ($connectionString.Split(';') | Where-Object { $_.Trim().StartsWith('Url=') } | Select-Object -First 1)
if (-not $url) { throw "デザイナの設定の ConnectionStrings:Pleasanter に Url がありません: $settingsPath" }
$url = $url.Trim().Substring('Url='.Length).TrimEnd('/')
$env:ConnectionStrings__Pleasanter = $connectionString

if (-not $NoAi -and -not $env:AISettings__OpenAIKey) {
    if (-not (Test-Path $aiSettingsPath)) {
        Set-Content -Path $aiSettingsPath -Encoding utf8 -Value @'
{
  "OpenAIEndPoint": "",
  "OpenAIKey": "",
  "ChatModel": ""
}
'@
        Write-Host "AI の設定のファイルを作りました: $aiSettingsPath" -ForegroundColor Yellow
        Write-Host '  OpenAIEndPoint = Azure OpenAI のエンドポイント (https://<リソース名>.openai.azure.com/)'
        Write-Host '  OpenAIKey      = キー'
        Write-Host '  ChatModel      = モデル (デプロイ) の名前。画像と PDF を受け取れるもの'
        Write-Host '3 つを入れて保存してから、もう一度実行してください (このファイルは Git の管理外です)。AI なしで起動するなら -NoAi。'
        exit 1
    }
    $ai = Get-Content -Raw $aiSettingsPath | ConvertFrom-Json -AsHashtable
    $missing = @('OpenAIEndPoint', 'OpenAIKey', 'ChatModel') | Where-Object { -not $ai.ContainsKey($_) -or [string]::IsNullOrWhiteSpace([string]$ai[$_]) }
    if ($missing) { throw "AI の設定が空です ($($missing -join ', ')): $aiSettingsPath (AI なしで起動するなら -NoAi)" }
    foreach ($name in $ai.Keys) {
        if (-not [string]::IsNullOrWhiteSpace([string]$ai[$name])) { Set-Item -Path "Env:AISettings__$name" -Value ([string]$ai[$name]) }
    }
}

if (-not $NoSso) {
    $env:PleasanterSso__Enabled = 'true'
    $env:PleasanterSso__TenantId = "$TenantId"
    $env:PleasanterSso__LoginUrl = "$url/users/login"
    $env:PleasanterSso__LogoutUrl = "$url/users/logout"
}

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = "http://localhost:$Port"

Write-Host "アプリ: http://localhost:$Port/  (ID とパスワードで入るときは http://localhost:$Port/login.html)"
Write-Host "プリザンター: $url/"
$serverProject = Join-Path $exampleDirectory 'LowCodeApp.Server'
$stampPath = Join-Path $serverProject 'obj/demo-build-commit.txt'
$commit = (& git -C $exampleDirectory rev-parse HEAD 2>$null)
if ($LASTEXITCODE -ne 0) { $commit = '' }
$builtCommit = if (Test-Path $stampPath) { (Get-Content -Raw $stampPath).Trim() } else { '' }
if ($Rebuild -or ($commit -and $commit -ne $builtCommit)) {
    Write-Host 'ビルドし直します (リポジトリを取り直した後の最初の起動・数分かかります)。'
    & dotnet build $serverProject --no-incremental -v quiet --nologo
    if ($LASTEXITCODE -ne 0) { throw 'ビルドに失敗しました。前に起動したアプリが動いていれば、止めてからもう一度実行してください。' }
    if ($commit) { Set-Content -Path $stampPath -Value $commit -NoNewline }
}

& dotnet run --project $serverProject --no-launch-profile
exit $LASTEXITCODE

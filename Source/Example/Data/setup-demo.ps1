#Requires -Version 7.0
<#
.SYNOPSIS
    サンプルアプリ (Source/Example) を、いまのリポジトリの内容でデモができる状態にする。

.DESCRIPTION
    プリザンターとサンプルアプリが一度動いた環境 (Docs/TestEnvironment.md・Docs/Example.md の手順が済んでいる) で、
    リポジトリを取り直した後に実行する。何度実行してもよい (済んでいることは飛ばす)。

      1. プリザンターに、足りないサンプルのサイトを作る (setup-pleasanter.ps1。既にあるサイトは残す)
      2. デザイナの設定 (Design/designer.settings.Development.json) の接続文字列の Sites を、実際のサイト ID に直す
      3. デザインのメタ情報 (Design/ServerFiles) を、プリザンターから取り直す
      4. AI アシスタントの補足文書 (Design/Resources/PleasanterMcp/sites.md) と、デモの台本 (Docs/Demo.md) の URL のサイト ID を直す
      5. デザインをデプロイする (デザイナの deploy コマンド)
      6. (-SsoLoginId を付けたとき) SSO で入る人を、CLB のユーザーに登録する
      7. (-PleasanterDirectory を付けたとき) プリザンターの MCP サーバーを有効にする (AI アシスタント用)

    プリザンターの URL と API キーは、デザイナの設定の接続文字列 (ConnectionStrings:Pleasanter) から読む。
    そこのキーが仮の値のときは -ApiKeyFile で本物のキーを渡す (デザイナの設定にも書き込む。このファイルは Git の管理外)。
    プリザンターは起動しておく。終わったら start-example.ps1 でアプリを起動する。

.PARAMETER ApiKeyFile
    プリザンターの API キーを 1 行だけ書いたファイル。最上位にサイトを作れる利用者のもの。省くと、デザイナの設定のキーを使う。

.PARAMETER SsoLoginId
    SSO で CLB に入れるプリザンターの利用者のログイン ID。CLB のユーザーに無ければ足す (メールの欄 = ログイン ID・管理者ではない)。

.PARAMETER PleasanterDirectory
    プリザンターのソースを置いたフォルダ (Implem.Pleasanter.sln のあるフォルダ)。
    App_Data/Parameters/McpServer.json の Enabled を true にする。変えたときは、プリザンターの再起動が要る。

.PARAMETER DesignerExe
    デザイナの exe。既定は Source/Example/LowCodeApp.Designer/bin の下で見つかったもの。

.EXAMPLE
    pwsh ./setup-demo.ps1 -SsoLoginId taro -PleasanterDirectory C:\GitHub\Implem.Pleasanter
#>
[CmdletBinding()]
param(
    [string] $ApiKeyFile,
    [string] $SsoLoginId,
    [string] $PleasanterDirectory,
    [string] $DesignerExe
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$exampleDirectory = Split-Path -Parent $PSScriptRoot
$designDirectory = Join-Path $exampleDirectory 'Design'
$settingsPath = Join-Path $designDirectory 'designer.settings.Development.json'
$workDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("clb-demo-setup-" + [System.Guid]::NewGuid().ToString('N'))

function Write-Step([string] $Text) { Write-Host ''; Write-Host "== $Text" -ForegroundColor Cyan }

function Get-ConnectionPart([string] $ConnectionString, [string] $Name) {
    foreach ($part in $ConnectionString.Split(';')) {
        $i = $part.IndexOf('=')
        if ($i -gt 0 -and $part.Substring(0, $i).Trim() -eq $Name) { return $part.Substring($i + 1).Trim() }
    }
    return $null
}

# デザイナのコマンドを実行する (終わるまで待つ)。結果のファイルの中身を返す
function Invoke-Designer([string[]] $Arguments, [string] $OutFile) {
    $p = Start-Process -FilePath $DesignerExe -ArgumentList ($Arguments + @('--out', "`"$OutFile`"")) -Wait -PassThru -WindowStyle Hidden
    $result = if (Test-Path $OutFile) { Get-Content -Raw $OutFile } else { '' }
    if ($p.ExitCode -ne 0) { throw "デザイナのコマンドが失敗しました ($($Arguments[0])・終了コード $($p.ExitCode))。`n$result" }
    return $result
}

if (-not (Test-Path $settingsPath)) {
    throw "デザイナの設定がありません: $settingsPath (Docs/Example.md の「2. デザイナの設定を作る」を先に行ってください)"
}
$settings = Get-Content -Raw $settingsPath | ConvertFrom-Json -AsHashtable
$connectionString = [string]$settings.ConnectionStrings.Pleasanter
$url = Get-ConnectionPart $connectionString 'Url'
$apiKey = if ($ApiKeyFile) { (Get-Content -Raw $ApiKeyFile).Trim() } else { Get-ConnectionPart $connectionString 'ApiKey' }
if (-not $url -or -not $apiKey -or $apiKey.StartsWith('<')) {
    throw "デザイナの設定の ConnectionStrings:Pleasanter に Url が無いか、API キーがありません。-ApiKeyFile で API キーのファイルを渡してください: $settingsPath"
}

if (-not $DesignerExe) {
    $found = Get-ChildItem -Path (Join-Path $exampleDirectory 'LowCodeApp.Designer/bin') -Filter 'LowCodeApp.Designer.exe' -Recurse -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $found) {
        throw 'デザイナの exe がありません。Source/Example/LowCodeApp.Designer を Visual Studio の MSBuild でビルドしてください (WPF なので dotnet build では作れません)。'
    }
    $DesignerExe = $found.FullName
}

New-Item -ItemType Directory -Path $workDirectory | Out-Null
try {
    Write-Step '1. プリザンターにサンプルのサイトを作る (既にあるサイトは残す)'
    $keyFile = Join-Path $workDirectory 'key.txt'
    Set-Content -Path $keyFile -Value $apiKey -NoNewline
    $output = & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'setup-pleasanter.ps1') -Url $url -ApiKeyFile $keyFile 2>&1 | ForEach-Object { "$_" }
    $setupExitCode = $LASTEXITCODE
    Remove-Item $keyFile -Force
    $output | ForEach-Object { Write-Host "  $_" }
    $sitesLine = $output | Where-Object { $_ -match '^Sites=' } | Select-Object -Last 1
    if ($setupExitCode -ne 0 -or -not $sitesLine) { throw 'サイトを作れませんでした。プリザンターが起動しているかを確かめてください。HTTP 401 のときは API キーが違います (デザイナの設定のキーが仮の値なら、-ApiKeyFile で本物のキーのファイルを渡す)。' }
    $sites = $sitesLine.Substring('Sites='.Length).Trim()
    $siteIds = @{}
    foreach ($pair in $sites.Split(',')) { $name, $id = $pair.Split(':'); $siteIds[$name] = $id }

    Write-Step '2. デザイナの設定の接続文字列 (API キーと Sites) を直す'
    $parts = @($connectionString.Split(';') | Where-Object { $_.Trim() -and -not $_.Trim().StartsWith('Sites=') -and -not $_.Trim().StartsWith('ApiKey=') })
    $settings.ConnectionStrings.Pleasanter = ($parts + "ApiKey=$apiKey" + "Sites=$sites") -join ';'
    $deployName = [string]$settings.CurrentDeployInfoName
    if (-not $deployName -or -not $settings.DeployInfo.ContainsKey($deployName)) { throw "デザイナの設定に、デプロイ先 (CurrentDeployInfoName と DeployInfo) がありません: $settingsPath" }
    $settings.DeployInfo[$deployName].AllowCliDeploy = $true
    Set-Content -Path $settingsPath -Value ($settings | ConvertTo-Json -Depth 20) -Encoding utf8
    Write-Host "  Sites=$sites"

    Write-Step '3. デザインのメタ情報をプリザンターから取り直す'
    & dotnet run --project (Join-Path $exampleDirectory 'Tools/UpdateMetadata') -- $designDirectory
    if ($LASTEXITCODE -ne 0) { throw 'メタ情報を更新できませんでした。' }

    Write-Step '4. AI アシスタントの補足文書のサイト ID を直す'
    $sitesDocPath = Join-Path $designDirectory 'Resources/PleasanterMcp/sites.md'
    $doc = [System.IO.File]::ReadAllText($sitesDocPath)
    $titles = [ordered]@{ '取引先' = 'Customers'; '案件' = 'Projects'; '作業' = 'Tasks'; '請求書' = 'Invoices'; '請求明細' = 'InvoiceLines' }
    $newDoc = $doc
    $oldToNew = @{}
    foreach ($title in $titles.Keys) {
        $id = $siteIds[$titles[$title]]
        $old = [regex]::Match($doc, "(?m)^## $title \(SiteId = (\d+)")
        if ($old.Success) { $oldToNew[$old.Groups[1].Value] = $id }
        $newDoc = [regex]::Replace($newDoc, "(?m)^(## $title \(SiteId = )\d+", "`${1}$id")
        $newDoc = [regex]::Replace($newDoc, "($title \(SiteId )\d+(\))", "`${1}$id`${2}")
    }
    if ($newDoc -ne $doc) { [System.IO.File]::WriteAllText($sitesDocPath, $newDoc); Write-Host '  直しました (このファイルの変更はコミットしないでください)。' } else { Write-Host '  変更なし。' }

    # デモの台本のプリザンターの URL (/items/<サイト ID>/index) も、同じ対応で直す
    $demoDocPath = Join-Path (Split-Path -Parent (Split-Path -Parent $exampleDirectory)) 'Docs/Demo.md'
    if (Test-Path $demoDocPath) {
        $demo = [System.IO.File]::ReadAllText($demoDocPath)
        $newDemo = [regex]::Replace($demo, '/items/(\d+)/index', { param($m) if ($oldToNew.ContainsKey($m.Groups[1].Value)) { "/items/$($oldToNew[$m.Groups[1].Value])/index" } else { $m.Value } })
        if ($newDemo -ne $demo) { [System.IO.File]::WriteAllText($demoDocPath, $newDemo); Write-Host '  Docs/Demo.md の URL を直しました (この変更もコミットしないでください)。' }
    }

    Write-Step '5. デザインをデプロイする'
    Invoke-Designer @('deploy', "`"$designDirectory`"") (Join-Path $workDirectory 'deploy.json') | Out-Null
    Write-Host "  デプロイ先: $($settings.DeployInfo[$deployName].Directory)"

    if ($SsoLoginId) {
        Write-Step "6. SSO で入る人を CLB のユーザーに登録する ($SsoLoginId)"
        if ($SsoLoginId -notmatch '^[A-Za-z0-9_.@+-]+$') { throw 'ログイン ID に使える文字は、英数字と _ . @ + - だけです (ほかの文字のときは、CLB の「ユーザー」の画面で登録してください)。' }
        $sqlFile = Join-Path $workDirectory 'sso-user.sql'
        Set-Content -Path $sqlFile -Encoding utf8 -Value @"
INSERT INTO app_users (user_name, name, email)
SELECT '$SsoLoginId', '$SsoLoginId', '$SsoLoginId'
WHERE NOT EXISTS (SELECT 1 FROM app_users WHERE email = '$SsoLoginId' OR user_name = '$SsoLoginId');
"@
        Invoke-Designer @('sql', "`"$designDirectory`"", '--datasource', 'Main', '--file', "`"$sqlFile`"") (Join-Path $workDirectory 'sql.json') | Out-Null
        Write-Host '  登録しました (既にあれば、そのまま)。'
    }

    if ($PleasanterDirectory) {
        Write-Step '7. プリザンターの MCP サーバーを有効にする'
        $mcpPath = Join-Path $PleasanterDirectory 'Implem.Pleasanter/App_Data/Parameters/McpServer.json'
        if (-not (Test-Path $mcpPath)) { throw "McpServer.json がありません: $mcpPath" }
        $mcp = [System.IO.File]::ReadAllText($mcpPath)
        # 最上位の Enabled だけを見る (RateLimit の下にも Enabled がある)
        if ((ConvertFrom-Json $mcp -AsHashtable).Enabled -ne $true) {
            $pattern = [regex]'\A(\s*\{\s*"Enabled"\s*:\s*)false'
            if (-not $pattern.IsMatch($mcp)) { throw "McpServer.json の先頭に Enabled がありません。手で最上位の Enabled を true にしてください: $mcpPath" }
            [System.IO.File]::WriteAllText($mcpPath, $pattern.Replace($mcp, '${1}true', 1))
            Write-Host '  有効にしました。プリザンターを起動し直してください。' -ForegroundColor Yellow
        }
        else { Write-Host '  既に有効です。' }
    }
}
finally {
    Remove-Item -Recurse -Force $workDirectory -ErrorAction SilentlyContinue
}

Write-Host ''
Write-Host '準備ができました。start-example.ps1 でアプリを起動してください。' -ForegroundColor Green

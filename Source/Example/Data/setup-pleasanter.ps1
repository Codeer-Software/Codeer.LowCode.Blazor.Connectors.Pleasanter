#Requires -Version 7.0
<#
.SYNOPSIS
    サンプルアプリ (Source/Example) が使うサイトとデータを、プリザンターに作る。

.DESCRIPTION
    プリザンターの API で、次の 5 つのサイトを最上位に作り、架空のサンプルデータを入れる。
      <接頭辞>取引先   (記録テーブル)   … 会社名・業種・電話番号・備考
      <接頭辞>案件     (記録テーブル)   … 案件名・取引先 (リンク)・区分・状況・金額・受注日・確認済・メモ
      <接頭辞>作業     (期限付きテーブル) … 作業名・案件 (リンク)・担当者・状況・開始・完了・作業量・進捗率
      <接頭辞>請求書   (記録テーブル)   … 件名・請求書番号・請求元・担当者・状態・請求日・支払期限・小計・消費税・合計・備考
      <接頭辞>請求明細 (記録テーブル)   … 品名・請求書 (リンク)・数量・単位・単価・金額
    終わりに、接続文字列の Sites に書く値 (Sites=Customers:<ID>,Projects:<ID>,Tasks:<ID>,Invoices:<ID>,InvoiceLines:<ID>) を表示する。

    作ったサイトには「サイト名」(SiteName) として <接頭辞>Customers / <接頭辞>Projects / <接頭辞>Tasks / <接頭辞>Invoices / <接頭辞>InvoiceLines を付ける。
    サイトは 2 つの組 (取引先・案件・作業 / 請求書・請求明細) に分かれていて、組ごとに、同じサイト名のサイトが 1 つも無ければ作る。
    既にある組は、-Recreate を付けたときは消してから作り直し、付けないときはそのまま残す (前の版で作った 3 つのサイトに、請求書の組だけを足せる)。
    (既にあるかを調べるのに、確認用のサイトを 1 つ作って、終わりに消す)

    API キーはテナントの管理者など、最上位にサイトを作れる利用者のもの。キーはこのファイルに書かず、引数かファイルで渡す。

.PARAMETER Url
    プリザンターのアプリのルート (仮想ディレクトリまで)。例: https://pleasanter.example.com/  http は localhost / 127.0.0.1 だけ。

.PARAMETER ApiKey
    API キー。

.PARAMETER ApiKeyFile
    API キーを 1 行だけ書いたファイルのパス (-ApiKey の代わり)。

.PARAMETER Recreate
    同じサイト名のサイトがあれば消してから作る (中のレコードも消える)。

.PARAMETER NamePrefix
    サイトのタイトルとサイト名の頭に付ける文字 (既定 "CLB見本_")。

.EXAMPLE
    pwsh ./setup-pleasanter.ps1 -Url http://localhost:59803/ -ApiKeyFile C:\secrets\pleasanter-api-key.txt
#>
[CmdletBinding(DefaultParameterSetName = 'KeyFile')]
param(
    [Parameter(Mandatory)] [string] $Url,
    [Parameter(Mandatory, ParameterSetName = 'Key')] [string] $ApiKey,
    [Parameter(Mandatory, ParameterSetName = 'KeyFile')] [string] $ApiKeyFile,
    [switch] $Recreate,
    [string] $NamePrefix = 'CLB見本_'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

# ---- 接続 ----

$uri = [Uri]$null
if (-not [Uri]::TryCreate($Url, [UriKind]::Absolute, [ref]$uri)) { throw "Url が URL の形ではありません: $Url" }
if ($uri.Scheme -ne 'https' -and -not ($uri.Scheme -eq 'http' -and $uri.Host -in @('localhost', '127.0.0.1'))) {
    throw 'Url は https:// で指定してください (http:// は localhost / 127.0.0.1 だけ)。'
}
$baseUrl = $Url.TrimEnd('/') + '/'

if ($PSCmdlet.ParameterSetName -eq 'KeyFile') {
    $ApiKey = (Get-Content -LiteralPath $ApiKeyFile -Raw).Trim()
}
if ([string]::IsNullOrWhiteSpace($ApiKey)) { throw 'API キーが空です。' }

# プリザンターの API を呼ぶ。成功 (HTTP 200 かつ StatusCode 200) なら応答の JSON を返し、それ以外は例外 (キーは入れない)
function Invoke-Pleasanter([string] $Path, [hashtable] $Body = @{}) {
    $payload = [ordered]@{ ApiVersion = 1.1; ApiKey = $ApiKey }
    foreach ($k in $Body.Keys) { $payload[$k] = $Body[$k] }
    $json = $payload | ConvertTo-Json -Depth 20 -Compress
    $response = Invoke-WebRequest -Uri ($baseUrl + $Path) -Method Post -ContentType 'application/json; charset=utf-8' `
        -Body ([Text.Encoding]::UTF8.GetBytes($json)) -SkipHttpErrorCheck -MaximumRedirection 0 -TimeoutSec 100
    $status = [int]$response.StatusCode
    $result = $null
    try { $result = $response.Content | ConvertFrom-Json } catch { }
    if ($status -ne 200 -or $null -eq $result -or $result.StatusCode -ne 200) {
        $message = if ($null -ne $result -and $result.PSObject.Properties['Message']) { $result.Message } else { '(JSON でない応答)' }
        throw "プリザンターの API が失敗しました: $Path HTTP $status $message"
    }
    return $result
}

# この実行で作ったサイト (途中で失敗したら消す)
$script:createdSiteIds = [System.Collections.Generic.List[long]]::new()

function New-Site([string] $Title, [string] $ReferenceType, [hashtable] $SiteSettings) {
    $r = Invoke-Pleasanter 'api/items/0/createsite' @{ Title = $Title; ReferenceType = $ReferenceType; SiteSettings = $SiteSettings }
    $script:createdSiteIds.Add([long]$r.Id)
    return [long]$r.Id
}

# サイト名で探す (見つからなければ -1)。起点 (StartId) は読めるサイトでなければならない
function Find-Site([long] $StartId, [string] $SiteName) {
    $r = Invoke-Pleasanter "api/items/$StartId/GetClosestSiteId" @{ FindSiteNames = @($SiteName) }
    return [long]$r.Data[0].SiteId
}

function Remove-Site([long] $SiteId) {
    Invoke-Pleasanter "api/items/$SiteId/deletesite" | Out-Null
}

# サイト名を付ける (サイトの更新として保存されるので、リンクの列の結び付きもここで登録される)
function Set-SiteName([long] $SiteId, [string] $SiteName) {
    Invoke-Pleasanter "api/items/$SiteId/updatesite" @{ SiteName = $SiteName } | Out-Null
}

function New-Record([long] $SiteId, [hashtable] $Record) {
    $r = Invoke-Pleasanter "api/items/$SiteId/create" $Record
    return [long]$r.Id
}

# ---- サイトの定義 ----

$tables = [ordered]@{
    Customers = @{ Title = "${NamePrefix}取引先"; SiteName = "${NamePrefix}Customers" }
    Projects  = @{ Title = "${NamePrefix}案件"; SiteName = "${NamePrefix}Projects" }
    Tasks     = @{ Title = "${NamePrefix}作業"; SiteName = "${NamePrefix}Tasks" }
    Invoices  = @{ Title = "${NamePrefix}請求書"; SiteName = "${NamePrefix}Invoices" }
    InvoiceLines = @{ Title = "${NamePrefix}請求明細"; SiteName = "${NamePrefix}InvoiceLines" }
}

# 一緒に作る・作り直すサイトの組 (組の中はリンクでつながっている)
$groups = [ordered]@{
    Basic   = @('Customers', 'Projects', 'Tasks')
    Invoice = @('Invoices', 'InvoiceLines')
}

$customersSettings = @{
    Columns          = @(
        @{ ColumnName = 'Title'; LabelText = '会社名' }
        @{ ColumnName = 'ClassA'; LabelText = '業種'; ChoicesText = "製造`n物流`n食品`n建設`n情報通信" }
        @{ ColumnName = 'ClassB'; LabelText = '電話番号' }
        @{ ColumnName = 'DescriptionA'; LabelText = '備考' }
    )
    EditorColumnHash = @{ General = @('Title', 'ClassA', 'ClassB', 'DescriptionA') }
    GridColumns      = @('ResultId', 'Title', 'ClassA', 'ClassB')
}

function Get-ProjectsSettings([long] $CustomersId) {
    @{
        Columns          = @(
            @{ ColumnName = 'Title'; LabelText = '案件名' }
            @{ ColumnName = 'ClassA'; LabelText = '取引先'; ChoicesText = "[[$CustomersId]]" }
            @{ ColumnName = 'ClassB'; LabelText = '区分'; ChoicesText = "新規`n追加`n保守" }
            @{ ColumnName = 'Status'; LabelText = '状況'; ChoicesText = "100,見込み`n200,提案中`n300,受注`n900,失注" }
            @{ ColumnName = 'NumA'; LabelText = '金額'; DecimalPlaces = 0; Unit = '円' }
            @{ ColumnName = 'DateA'; LabelText = '受注日'; EditorFormat = 'Ymd' }
            @{ ColumnName = 'CheckA'; LabelText = '確認済' }
            @{ ColumnName = 'DescriptionA'; LabelText = 'メモ' }
            @{ ColumnName = 'AttachmentsA'; LabelText = '資料' }
        )
        # リンクの列は ChoicesText だけでなく Links にも書く (API で作ったサイトは ChoicesText から Links を作らない。無いとリンクとして扱われない)
        Links            = @(@{ ColumnName = 'ClassA'; SiteId = $CustomersId })
        EditorColumnHash = @{ General = @('Title', 'ClassA', 'ClassB', 'Status', 'NumA', 'DateA', 'CheckA', 'DescriptionA', 'AttachmentsA') }
        GridColumns      = @('ResultId', 'Title', 'ClassA', 'ClassB', 'Status', 'NumA', 'DateA', 'CheckA')
    }
}

function Get-TasksSettings([long] $ProjectsId) {
    @{
        Columns          = @(
            @{ ColumnName = 'Title'; LabelText = '作業名' }
            @{ ColumnName = 'ClassA'; LabelText = '案件'; ChoicesText = "[[$ProjectsId]]" }
            @{ ColumnName = 'ClassB'; LabelText = '担当者'; ChoicesText = "佐藤`n鈴木`n高橋`n田中" }
            @{ ColumnName = 'StartTime'; LabelText = '開始' }
            @{ ColumnName = 'CompletionTime'; LabelText = '完了' }
            @{ ColumnName = 'WorkValue'; LabelText = '作業量' }
        )
        Links            = @(@{ ColumnName = 'ClassA'; SiteId = $ProjectsId })
        EditorColumnHash = @{ General = @('Title', 'ClassA', 'ClassB', 'Status', 'StartTime', 'CompletionTime', 'WorkValue', 'ProgressRate') }
        GridColumns      = @('IssueId', 'Title', 'ClassA', 'ClassB', 'Status', 'StartTime', 'CompletionTime', 'WorkValue', 'ProgressRate')
    }
}

$invoicesSettings = @{
    Columns          = @(
        @{ ColumnName = 'Title'; LabelText = '件名' }
        @{ ColumnName = 'ClassA'; LabelText = '請求書番号' }
        @{ ColumnName = 'ClassB'; LabelText = '請求元'; ChoicesText = "見本機工`n架空ベアリング`nサンプル電機`nテスト油圧" }
        @{ ColumnName = 'ClassC'; LabelText = '担当者'; ChoicesText = "佐藤`n鈴木`n高橋`n田中" }
        @{ ColumnName = 'Status'; LabelText = '状態'; ChoicesText = "100,未確認`n200,確認済`n300,支払済`n400,差戻" }
        @{ ColumnName = 'DateA'; LabelText = '請求日'; EditorFormat = 'Ymd' }
        @{ ColumnName = 'DateB'; LabelText = '支払期限'; EditorFormat = 'Ymd' }
        @{ ColumnName = 'NumA'; LabelText = '小計'; DecimalPlaces = 0; Unit = '円' }
        @{ ColumnName = 'NumB'; LabelText = '消費税'; DecimalPlaces = 0; Unit = '円' }
        @{ ColumnName = 'NumC'; LabelText = '合計'; DecimalPlaces = 0; Unit = '円' }
        @{ ColumnName = 'DescriptionA'; LabelText = '備考' }
    )
    EditorColumnHash = @{ General = @('ClassA', 'Title', 'ClassB', 'ClassC', 'Status', 'DateA', 'DateB', 'NumA', 'NumB', 'NumC', 'DescriptionA') }
    GridColumns      = @('ResultId', 'ClassA', 'Title', 'ClassB', 'ClassC', 'Status', 'DateA', 'DateB', 'NumC')
}

function Get-InvoiceLinesSettings([long] $InvoicesId) {
    @{
        Columns          = @(
            @{ ColumnName = 'Title'; LabelText = '品名' }
            @{ ColumnName = 'ClassA'; LabelText = '請求書'; ChoicesText = "[[$InvoicesId]]" }
            @{ ColumnName = 'ClassB'; LabelText = '単位' }
            @{ ColumnName = 'NumA'; LabelText = '数量'; DecimalPlaces = 0 }
            @{ ColumnName = 'NumB'; LabelText = '単価'; DecimalPlaces = 0; Unit = '円' }
            @{ ColumnName = 'NumC'; LabelText = '金額'; DecimalPlaces = 0; Unit = '円' }
        )
        Links            = @(@{ ColumnName = 'ClassA'; SiteId = $InvoicesId })
        EditorColumnHash = @{ General = @('ClassA', 'Title', 'NumA', 'ClassB', 'NumB', 'NumC') }
        GridColumns      = @('ResultId', 'ClassA', 'Title', 'NumA', 'ClassB', 'NumB', 'NumC')
    }
}

# ---- サンプルデータ (架空) ----

$customers = @(
    @{ Title = '見本工業株式会社'; Industry = '製造'; Phone = '03-0000-0101'; Note = '主要取引先' }
    @{ Title = '架空物流株式会社'; Industry = '物流'; Phone = '06-0000-0202'; Note = '' }
    @{ Title = 'サンプル食品株式会社'; Industry = '食品'; Phone = '052-000-0303'; Note = '月末締め' }
    @{ Title = 'テスト建設株式会社'; Industry = '建設'; Phone = '092-000-0404'; Note = '' }
    @{ Title = '例示システムズ株式会社'; Industry = '情報通信'; Phone = '011-000-0505'; Note = '紹介元: 見本工業' }
)

# Customer = $customers の添字。Status: 100 見込み / 200 提案中 / 300 受注 / 900 失注
$projects = @(
    @{ Title = '生産管理システムの更新'; Customer = 0; Kind = '追加'; Status = 300; Amount = 4800000; Ordered = '2026/04/15'; Checked = $true; Memo = '第 1 期は 9 月まで' }
    @{ Title = '倉庫の在庫照会画面'; Customer = 1; Kind = '新規'; Status = 300; Amount = 2350000; Ordered = '2026/05/20'; Checked = $true; Memo = '' }
    @{ Title = '配送ルートの見直し'; Customer = 1; Kind = '新規'; Status = 200; Amount = 1200000; Ordered = $null; Checked = $false; Memo = '見積を提出済み' }
    @{ Title = '店舗の売上集計'; Customer = 2; Kind = '新規'; Status = 100; Amount = 900000; Ordered = $null; Checked = $false; Memo = '' }
    @{ Title = '原価計算の保守'; Customer = 2; Kind = '保守'; Status = 300; Amount = 600000; Ordered = '2026/06/01'; Checked = $true; Memo = '' }
    @{ Title = '現場日報アプリ'; Customer = 3; Kind = '新規'; Status = 200; Amount = 3000000; Ordered = $null; Checked = $false; Memo = 'デモを 2 回実施' }
    @{ Title = '安全書類の電子化'; Customer = 3; Kind = '追加'; Status = 900; Amount = 1500000; Ordered = $null; Checked = $true; Memo = '予算の都合で見送り' }
    @{ Title = '社内ポータルの改修'; Customer = 4; Kind = '追加'; Status = 300; Amount = 2000000; Ordered = '2026/07/10'; Checked = $false; Memo = '' }
    @{ Title = '問い合わせ管理'; Customer = 4; Kind = '新規'; Status = 100; Amount = 1800000; Ordered = $null; Checked = $false; Memo = '' }
    @{ Title = '設備点検の記録'; Customer = 0; Kind = '新規'; Status = 200; Amount = 2700000; Ordered = $null; Checked = $false; Memo = '' }
    @{ Title = '年次保守 2026'; Customer = 0; Kind = '保守'; Status = 300; Amount = 1000000; Ordered = '2026/04/01'; Checked = $true; Memo = '' }
    @{ Title = 'EDI 連携'; Customer = 2; Kind = '追加'; Status = 100; Amount = 2200000; Ordered = $null; Checked = $false; Memo = '取引先の仕様待ち' }
)

# Project = $projects の添字。Status: 100 未着手 / 150 準備中 / 200 実施中 / 300 レビュー中 / 900 完了 / 910 保留
$tasks = @(
    @{ Title = '現行の画面の調査'; Project = 0; Person = '佐藤'; Status = 900; Start = '2026/04/20'; End = '2026/04/30'; Work = 16; Progress = 100 }
    @{ Title = 'データ移行の設計'; Project = 0; Person = '鈴木'; Status = 200; Start = '2026/05/07'; End = '2026/06/15'; Work = 40; Progress = 60 }
    @{ Title = '帳票の作成'; Project = 0; Person = '高橋'; Status = 100; Start = '2026/06/16'; End = '2026/07/31'; Work = 32; Progress = 0 }
    @{ Title = '受け入れテスト'; Project = 0; Person = '佐藤'; Status = 100; Start = '2026/08/01'; End = '2026/09/15'; Work = 24; Progress = 0 }
    @{ Title = '在庫の画面の試作'; Project = 1; Person = '田中'; Status = 900; Start = '2026/05/25'; End = '2026/06/10'; Work = 20; Progress = 100 }
    @{ Title = '在庫の照会の実装'; Project = 1; Person = '田中'; Status = 300; Start = '2026/06/11'; End = '2026/07/20'; Work = 48; Progress = 90 }
    @{ Title = '倉庫での操作説明'; Project = 1; Person = '鈴木'; Status = 150; Start = '2026/07/21'; End = '2026/07/31'; Work = 8; Progress = 10 }
    @{ Title = '配送データの分析'; Project = 2; Person = '高橋'; Status = 200; Start = '2026/06/01'; End = '2026/06/30'; Work = 24; Progress = 40 }
    @{ Title = '原価の再計算の修正'; Project = 4; Person = '佐藤'; Status = 900; Start = '2026/06/05'; End = '2026/06/12'; Work = 6; Progress = 100 }
    @{ Title = '月次の保守報告'; Project = 4; Person = '佐藤'; Status = 200; Start = '2026/07/01'; End = '2027/03/31'; Work = 12; Progress = 30 }
    @{ Title = '日報の画面のデモ'; Project = 5; Person = '鈴木'; Status = 900; Start = '2026/06/20'; End = '2026/06/25'; Work = 8; Progress = 100 }
    @{ Title = '見積の再提出'; Project = 5; Person = '田中'; Status = 910; Start = '2026/07/01'; End = '2026/07/15'; Work = 4; Progress = 0 }
    @{ Title = 'ポータルの要件の整理'; Project = 7; Person = '高橋'; Status = 900; Start = '2026/07/15'; End = '2026/07/31'; Work = 16; Progress = 100 }
    @{ Title = 'お知らせ機能の実装'; Project = 7; Person = '高橋'; Status = 200; Start = '2026/08/01'; End = '2026/09/10'; Work = 40; Progress = 50 }
    @{ Title = '権限の設定'; Project = 7; Person = '田中'; Status = 100; Start = '2026/09/11'; End = '2026/09/30'; Work = 12; Progress = 0 }
    @{ Title = '点検の項目のヒアリング'; Project = 9; Person = '鈴木'; Status = 200; Start = '2026/08/05'; End = '2026/08/20'; Work = 10; Progress = 70 }
    @{ Title = 'サーバーの更新'; Project = 10; Person = '佐藤'; Status = 900; Start = '2026/04/10'; End = '2026/04/20'; Work = 12; Progress = 100 }
    @{ Title = 'バックアップの確認'; Project = 10; Person = '田中'; Status = 300; Start = '2026/10/01'; End = '2026/10/10'; Work = 4; Progress = 80 }
    @{ Title = '障害の問い合わせ対応'; Project = 10; Person = '高橋'; Status = 150; Start = '2026/11/01'; End = '2026/11/30'; Work = 6; Progress = 20 }
    @{ Title = '連携の仕様の確認'; Project = 11; Person = '鈴木'; Status = 910; Start = '2026/09/01'; End = '2026/09/30'; Work = 8; Progress = 0 }
)

# Lines: 品名・数量・単位・単価。Status: 100 未確認 / 200 確認済 / 300 支払済 / 400 差戻
$invoices = @(
    @{ No = 'MK-2026-0801'; Title = '8 月分 搬送ベルト'; Supplier = '見本機工'; Person = '田中'; Status = 300; Date = '2026/08/31'; Due = '2026/09/30'; Note = ''
        Lines = @(@('搬送ベルト A-45', 10, '本', 980), @('搬送ベルト B-60', 4, '本', 1450))
    }
    @{ No = 'SD-26090012'; Title = '制御盤の部品'; Supplier = 'サンプル電機'; Person = '鈴木'; Status = 200; Date = '2026/09/05'; Due = '2026/10/20'; Note = '至急対応分'
        Lines = @(@('リレー 24V', 2, '個', 1600), @('近接センサ PX-10', 1, '個', 4800), @('取付・結線工事', 1, '式', 18000))
    }
)

# ---- 作る ----

Write-Host "サイトを作ります ($baseUrl)"

# 確認用のサイトを作り、そこを起点に同じサイト名のサイトを探す (終わりに消す)
function Find-Existing([long] $StartId) {
    $found = [ordered]@{}
    foreach ($name in $tables.Keys) {
        $id = Find-Site $StartId $tables[$name].SiteName
        if ($id -gt 0) { $found[$name] = $id }
    }
    return $found
}

$ids = [ordered]@{}
$create = @()
$completed = $false
$probeId = New-Site "${NamePrefix}確認用" 'Results' $customersSettings
try {
    $existing = Find-Existing $probeId

    # -Recreate: 同じサイト名のサイトを消す (サイト名が重なっていれば残りも見つかるまで繰り返す)
    if ($Recreate) {
        for ($round = 0; $existing.Count -gt 0; $round++) {
            if ($round -ge 10) { throw '同じサイト名のサイトを消しきれませんでした。' }
            foreach ($entry in $existing.GetEnumerator()) {
                Write-Host "既存のサイトを消します: $($entry.Value) ($($tables[$entry.Key].SiteName))"
                Remove-Site $entry.Value
            }
            $existing = Find-Existing $probeId
        }
    }

    # 組ごとに、1 つも無ければ作る。全部あれば残す。一部だけあるときは作らない (リンクの先が決まらない)
    foreach ($group in $groups.GetEnumerator()) {
        $present = @($group.Value | Where-Object { $existing.Contains($_) })
        if ($present.Count -eq 0) { $create += $group.Key; continue }
        if ($present.Count -ne $group.Value.Count) {
            throw "サイトの一部だけが既にあります ($(($present | ForEach-Object { $tables[$_].SiteName }) -join ', '))。残っているサイトをプリザンターで消すか、-Recreate を付けてください (-Recreate は 5 つのサイトを全部消して作り直します)。"
        }
        foreach ($name in $group.Value) {
            $ids[$name] = $existing[$name]
            Write-Host "既にあります: $($tables[$name].SiteName) ($($existing[$name]))"
        }
    }

    # サイトとデータを作る。途中で失敗した・止められたときは、この実行で作ったサイトを finally で消す (半端なサイトを残さない)
    if ($create -contains 'Basic') {
        $customersId = New-Site $tables.Customers.Title 'Results' $customersSettings
        Set-SiteName $customersId $tables.Customers.SiteName
        $projectsId = New-Site $tables.Projects.Title 'Results' (Get-ProjectsSettings $customersId)
        Set-SiteName $projectsId $tables.Projects.SiteName
        $tasksId = New-Site $tables.Tasks.Title 'Issues' (Get-TasksSettings $projectsId)
        Set-SiteName $tasksId $tables.Tasks.SiteName
        $ids.Customers = $customersId; $ids.Projects = $projectsId; $ids.Tasks = $tasksId
    }
    if ($create -contains 'Invoice') {
        $invoicesId = New-Site $tables.Invoices.Title 'Results' $invoicesSettings
        Set-SiteName $invoicesId $tables.Invoices.SiteName
        $invoiceLinesId = New-Site $tables.InvoiceLines.Title 'Results' (Get-InvoiceLinesSettings $invoicesId)
        Set-SiteName $invoiceLinesId $tables.InvoiceLines.SiteName
        $ids.Invoices = $invoicesId; $ids.InvoiceLines = $invoiceLinesId
    }
    if ($create -contains 'Basic') {
        $customerIds = foreach ($c in $customers) {
            New-Record $customersId @{
                Title           = $c.Title
                ClassHash       = @{ ClassA = $c.Industry; ClassB = $c.Phone }
                DescriptionHash = @{ DescriptionA = $c.Note }
            }
        }
        Write-Host "  取引先: $($customerIds.Count) 件"

        $projectIds = foreach ($p in $projects) {
            $record = @{
                Title           = $p.Title
                Status          = $p.Status
                ClassHash       = @{ ClassA = [string]$customerIds[$p.Customer]; ClassB = $p.Kind }
                NumHash         = @{ NumA = $p.Amount }
                CheckHash       = @{ CheckA = $p.Checked }
                DescriptionHash = @{ DescriptionA = $p.Memo }
            }
            if ($p.Ordered) { $record.DateHash = @{ DateA = $p.Ordered } }
            New-Record $projectsId $record
        }
        Write-Host "  案件: $($projectIds.Count) 件"

        $taskIds = foreach ($t in $tasks) {
            New-Record $tasksId @{
                Title          = $t.Title
                Status         = $t.Status
                StartTime      = $t.Start
                CompletionTime = $t.End
                WorkValue      = $t.Work
                ProgressRate   = $t.Progress
                ClassHash      = @{ ClassA = [string]$projectIds[$t.Project]; ClassB = $t.Person }
            }
        }
        Write-Host "  作業: $($taskIds.Count) 件"
    }

    if ($create -contains 'Invoice') {
        $lineCount = 0
        foreach ($v in $invoices) {
            $subtotal = 0
            foreach ($l in $v.Lines) { $subtotal += $l[1] * $l[3] }
            $tax = [Math]::Floor($subtotal / 10)
            $invoiceId = New-Record $invoicesId @{
                Title           = $v.Title
                Status          = $v.Status
                ClassHash       = @{ ClassA = $v.No; ClassB = $v.Supplier; ClassC = $v.Person }
                DateHash        = @{ DateA = $v.Date; DateB = $v.Due }
                NumHash         = @{ NumA = $subtotal; NumB = $tax; NumC = $subtotal + $tax }
                DescriptionHash = @{ DescriptionA = $v.Note }
            }
            foreach ($l in $v.Lines) {
                New-Record $invoiceLinesId @{
                    Title     = $l[0]
                    ClassHash = @{ ClassA = [string]$invoiceId; ClassB = $l[2] }
                    NumHash   = @{ NumA = $l[1]; NumB = $l[3]; NumC = $l[1] * $l[3] }
                } | Out-Null
                $lineCount++
            }
        }
        Write-Host "  請求書: $($invoices.Count) 件 / 請求明細: $lineCount 件"
    }
    $completed = $true
}
finally {
    if (-not $completed) {
        foreach ($id in $script:createdSiteIds) {
            if ($id -eq $probeId) { continue }
            try { Remove-Site $id } catch { Write-Warning "作りかけのサイトを消せませんでした: $id" }
        }
    }
    try { Remove-Site $probeId } catch { Write-Warning "確認用のサイトを消せませんでした: $probeId ($($_.Exception.Message))" }
}

Write-Host ''
if ($create.Count -eq 0) { Write-Host '同じサイト名のサイトが既にあるので、何も作りませんでした (作り直すときは -Recreate)。' }
Write-Host '接続文字列の Sites:'
Write-Host ('Sites=' + (($tables.Keys | ForEach-Object { "${_}:$($ids[$_])" }) -join ','))

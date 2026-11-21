<#
.SYNOPSIS
    Tạo CSDL bản sao cho cms-alarm-next từ CSDL của CMS cũ (PostgreSQL): monitoringdb → cmsalarm_next.

.DESCRIPTION
    CHỈ CHẠY TRÊN MÁY DEV. Script tạo một CSDL mới trên PostgreSQL cục bộ và KHÔNG ghi gì vào CSDL nguồn.
    Cách làm: pg_dump (định dạng custom, ảnh chụp nhất quán, chạy được khi CMS cũ đang kết nối) → createdb (cùng encoding / collation
    với nguồn) → pg_restore → so số dòng từng bảng nguồn / đích. Tệp .dump được giữ lại, không tự xoá.

    Mật khẩu: KHÔNG truyền qua tham số. Đặt trong pgpass (%APPDATA%\postgresql\pgpass.conf) hoặc biến môi trường PGPASSWORD
    của phiên PowerShell trước khi chạy. Các lệnh dùng -w (không hỏi mật khẩu) — thiếu mật khẩu thì báo lỗi.

    Bản sao chứa dữ liệu nhạy cảm của CMS cũ (tbldevice.password, tbluser…): giữ trên máy dev, không đưa vào repo.

.EXAMPLE
    .\scripts\dev\New-CmsAlarmNextDb.ps1
    .\scripts\dev\New-CmsAlarmNextDb.ps1 -Replace        # xoá cmsalarm_next cũ rồi tạo lại (hỏi xác nhận)
#>
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
param(
    [string]$PgBin = 'C:\Program Files\PostgreSQL\18\bin',
    [string]$HostName = 'localhost',
    [int]$Port = 5432,
    [string]$User = 'postgres',
    [string]$Source = 'monitoringdb',
    [string]$Target = 'cmsalarm_next',
    [string]$DumpDir = (Join-Path $env:TEMP 'cmsalarmnext-db'),
    [switch]$Replace
)

$ErrorActionPreference = 'Stop'

function Get-PgTool([string]$Name) {
    $path = Join-Path $PgBin "$Name.exe"
    if (-not (Test-Path $path)) { throw "Không thấy $path — kiểm tham số -PgBin" }
    return $path
}

function Invoke-PgQuery([string]$Database, [string]$Sql) {
    $psql = Get-PgTool 'psql'
    $output = & $psql -h $HostName -p $Port -U $User -w -X -A -t -F '|' -v ON_ERROR_STOP=1 -d $Database -c $Sql
    if ($LASTEXITCODE -ne 0) { throw "psql lỗi (CSDL $Database, mã $LASTEXITCODE)" }
    return @($output | Where-Object { $_ -ne '' })
}

function Get-RowCounts([string]$Database) {
    # Đếm chính xác (count(*)) mọi bảng trong schema public, một truy vấn
    $sql = "SELECT table_name, (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', table_schema, table_name), false, true, '')))[1]::text " +
           "FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY 1"
    $counts = [ordered]@{}
    foreach ($line in Invoke-PgQuery $Database $sql) {
        $parts = $line.Split('|')
        $counts[$parts[0]] = [long]$parts[1]
    }
    return $counts
}

# ── Chặn trước khi làm gì: không bao giờ ghi vào CSDL nguồn
foreach ($name in @($Source, $Target)) {
    if ($name -notmatch '^[a-z0-9_]+$') { throw "Tên CSDL không hợp lệ: '$name' (chỉ a-z, 0-9, _)" }
}
if ($Source -eq $Target) { throw 'CSDL đích trùng CSDL nguồn — dừng' }

$sourceInfo = @(Invoke-PgQuery 'postgres' "SELECT pg_encoding_to_char(encoding), datcollate, datctype FROM pg_database WHERE datname = '$Source'")
if ($sourceInfo.Count -ne 1) { throw "Không thấy CSDL nguồn '$Source'" }
$encoding, $collate, $ctype = $sourceInfo[0].Split('|')

$targetExists = @(Invoke-PgQuery 'postgres' "SELECT 1 FROM pg_database WHERE datname = '$Target'").Count -eq 1
if ($targetExists -and -not $Replace) { throw "CSDL '$Target' đã có — thêm -Replace nếu muốn xoá và tạo lại" }

Write-Host "Nguồn: $Source ($encoding, $collate) → đích: $Target trên ${HostName}:$Port"
$before = Get-RowCounts $Source

# ── 1. Dump nguồn (chỉ đọc)
New-Item -ItemType Directory -Force -Path $DumpDir | Out-Null
$dumpFile = Join-Path $DumpDir ("{0}_{1:yyyyMMdd-HHmmss}.dump" -f $Source, (Get-Date))
& (Get-PgTool 'pg_dump') -h $HostName -p $Port -U $User -w -Fc -d $Source -f $dumpFile
if ($LASTEXITCODE -ne 0) { throw "pg_dump lỗi (mã $LASTEXITCODE)" }
Write-Host "Đã dump: $dumpFile"

# ── 2. Tạo đích (xoá bản cũ nếu được phép)
if ($targetExists) {
    if (-not $PSCmdlet.ShouldProcess($Target, 'DROP DATABASE')) { Write-Host 'Huỷ — không thay đổi gì.'; return }
    & (Get-PgTool 'dropdb') -h $HostName -p $Port -U $User -w --if-exists $Target
    if ($LASTEXITCODE -ne 0) { throw "dropdb lỗi (mã $LASTEXITCODE)" }
}

& (Get-PgTool 'createdb') -h $HostName -p $Port -U $User -w -E $encoding "--lc-collate=$collate" "--lc-ctype=$ctype" -T template0 $Target
if ($LASTEXITCODE -ne 0) { throw "createdb lỗi (mã $LASTEXITCODE)" }

# ── 3. Nạp dữ liệu
& (Get-PgTool 'pg_restore') -h $HostName -p $Port -U $User -w --no-owner --exit-on-error -d $Target $dumpFile
if ($LASTEXITCODE -ne 0) { throw "pg_restore lỗi (mã $LASTEXITCODE) — CSDL '$Target' có thể dở dang, chạy lại với -Replace" }

# ── 4. Đối soát số dòng
$after = Get-RowCounts $Source
$copy = Get-RowCounts $Target
$rows = foreach ($table in $before.Keys) {
    [pscustomobject]@{
        Bang      = $table
        Nguon     = $before[$table]
        BanSao    = $copy[$table]
        NguonSau  = $after[$table]
        # Nguồn đổi trong lúc sao (CMS cũ đang ghi): bản sao là ảnh chụp lúc dump, chỉ cần nằm giữa hai lần đếm
        Khop      = ($copy[$table] -ge [math]::Min($before[$table], $after[$table]) -and $copy[$table] -le [math]::Max($before[$table], $after[$table]))
    }
}
$rows | Format-Table -AutoSize | Out-String | Write-Host

$missing = @($copy.Keys | Where-Object { -not $before.Contains($_) }) + @($before.Keys | Where-Object { -not $copy.Contains($_) })
if ($missing.Count -gt 0 -or @($rows | Where-Object { -not $_.Khop }).Count -gt 0) {
    throw 'Số dòng / danh sách bảng của bản sao KHÁC nguồn — xem bảng trên'
}
if (@($rows | Where-Object { $_.Nguon -ne $_.NguonSau }).Count -gt 0) {
    Write-Warning 'Số dòng nguồn đổi trong lúc sao (CMS cũ đang ghi) — bản sao là ảnh chụp lúc dump.'
}

Write-Host "Xong: '$Target' có $($copy.Count) bảng, số dòng khớp nguồn. Tệp dump giữ tại $dumpFile"

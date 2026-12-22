param(
    [Parameter(Mandatory=$false)]
    [string]$HardwareId = "ALL-MACHINES",

    [ValidateSet("6Months", "1Year", "Lifetime")]
    [string]$Plan = "Lifetime",

    [string]$PrivateKeyPath = "",

    [switch]$InitKeyPair
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($PrivateKeyPath)) {
    $PrivateKeyPath = Join-Path $PSScriptRoot "private\license-signing-key.json"
}

function ConvertTo-Base64Url([byte[]]$Bytes) {
    return ([Convert]::ToBase64String($Bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

if ($InitKeyPair) {
    $privDir = Split-Path -Parent $PrivateKeyPath
    if (-not (Test-Path $privDir)) { New-Item -ItemType Directory -Force -Path $privDir | Out-Null }
    $ecdsaNew = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
    $p = $ecdsaNew.ExportParameters($true)
    $obj = [ordered]@{
        curve = "nistP256"
        x     = [Convert]::ToBase64String($p.Q.X)
        y     = [Convert]::ToBase64String($p.Q.Y)
        d     = [Convert]::ToBase64String($p.D)
    }
    [System.IO.File]::WriteAllText($PrivateKeyPath, ($obj | ConvertTo-Json), (New-Object System.Text.UTF8Encoding($false)))
    $ecdsaNew.Dispose()

    Write-Host "Đã tạo cặp khóa ECDSA P-256 mới tại: $PrivateKeyPath" -ForegroundColor Green
    Write-Host "CHÚ Ý: Giữ bí mật tệp này và KHÔNG đưa lên Git!" -ForegroundColor Yellow
    Write-Host "Cập nhật Public Key sau vào Services/LicenseService.cs:" -ForegroundColor Cyan
    Write-Host "  PublicKeyXBase64 = `"$($obj.x)`""
    Write-Host "  PublicKeyYBase64 = `"$($obj.y)`""
    exit 0
}

if (-not (Test-Path $PrivateKeyPath)) {
    throw "Không tìm thấy khóa riêng tư tại '$PrivateKeyPath'. Hãy chạy lại với tham số -InitKeyPair hoặc chỉ định -PrivateKeyPath."
}

$keyData = Get-Content -Path $PrivateKeyPath -Raw | ConvertFrom-Json
$ecParams = New-Object System.Security.Cryptography.ECParameters
$ecParams.Curve = [System.Security.Cryptography.ECCurve+NamedCurves]::nistP256
$qPoint = New-Object System.Security.Cryptography.ECPoint
$qPoint.X = [Convert]::FromBase64String($keyData.x)
$qPoint.Y = [Convert]::FromBase64String($keyData.y)
$ecParams.Q = $qPoint
$ecParams.D = [Convert]::FromBase64String($keyData.d)

$Hw = $HardwareId.Trim().ToUpperInvariant()

switch ($Plan) {
    "6Months"  { $Code = "ST6M"; $Expiry = (Get-Date).AddMonths(6).ToString("yyyyMMdd") }
    "1Year"    { $Code = "ST1Y"; $Expiry = (Get-Date).AddYears(1).ToString("yyyyMMdd") }
    "Lifetime" { $Code = "STPR"; $Expiry = "20991231" }
}

$Payload = "$Code|$Expiry|$Hw"
$PayloadBytes = [System.Text.Encoding]::UTF8.GetBytes($Payload)

$ecdsa = [System.Security.Cryptography.ECDsa]::Create($ecParams)
try {
    $SigBytes = $ecdsa.SignData($PayloadBytes, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
} finally {
    $ecdsa.Dispose()
}

$LicenseKey = "ST2.$(ConvertTo-Base64Url $PayloadBytes).$(ConvertTo-Base64Url $SigBytes)"

Write-Host ""
Write-Host "=== CÔNG CỤ CẤP MÃ BẢN QUYỀN SỔ TRỌ (ECDSA P-256) ===" -ForegroundColor Cyan
Write-Host "Mã máy khách hàng : $Hw"
Write-Host "Gói bản quyền     : $Plan ($Code)"
Write-Host "Ngày hết hạn      : $Expiry"
Write-Host "MÃ KÍCH HOẠT      : $LicenseKey" -ForegroundColor Green
Write-Host ""

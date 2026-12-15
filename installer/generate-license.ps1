param(
    [Parameter(Mandatory=$false)]
    [string]$HardwareId = "ALL-MACHINES",

    [ValidateSet("6Months", "1Year", "Lifetime")]
    [string]$Plan = "Lifetime"
)

$Secret = "SoTro-Commercial-Edition-2026-SecretKey-v1"
$Hw = $HardwareId.Trim().ToUpperInvariant()

switch ($Plan) {
    "6Months"  { $Code = "ST6M"; $Expiry = (Get-Date).AddMonths(6).ToString("yyyyMMdd") }
    "1Year"    { $Code = "ST1Y"; $Expiry = (Get-Date).AddYears(1).ToString("yyyyMMdd") }
    "Lifetime" { $Code = "STPR"; $Expiry = "20991231" }
}

$Payload = "$Code|$Expiry|$Hw"
$Hmac = New-Object System.Security.Cryptography.HMACSHA256
$Hmac.Key = [System.Text.Encoding]::UTF8.GetBytes($Secret)
$HashBytes = $Hmac.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Payload))
$Hex = ([System.BitConverter]::ToString($HashBytes) -replace '-', '').Substring(0, 8)

$LicenseKey = "$Code-$Expiry-$($Hex.Substring(0,4))-$($Hex.Substring(4,4))"

Write-Host ""
Write-Host "=== CÔNG CỤ CẤP MÃ BẢN QUYỀN SỔ TRỌ (DÀNH CHO CHỦ PHẦN MỀM) ===" -ForegroundColor Cyan
Write-Host "Mã máy khách hàng : $Hw"
Write-Host "Gói bản quyền     : $Plan ($Code)"
Write-Host "Ngày hết hạn      : $Expiry"
Write-Host "MÃ KÍCH HOẠT      : $LicenseKey" -ForegroundColor Green
Write-Host ""


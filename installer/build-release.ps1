param(
    [string]$Version = "1.1.0",
    [string]$DownloadBaseUrl = "relative",
    [string]$ReleaseNotes = "Phiên bản Sổ Trọ v1.1.0 — Nâng cấp bảo mật, migration CSDL an toàn, Backup/Restore và Auto-Update có chữ ký số.",
    [string]$PrivateKeyPath = "",
    [switch]$Mandatory
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$DesktopProj = Join-Path $RepoRoot "UniStayDesktop.csproj"
$PublishDir = Join-Path $RepoRoot "publish\win-x64"
$ReleasesDir = Join-Path $RepoRoot "releases"

if ([string]::IsNullOrWhiteSpace($PrivateKeyPath)) {
    $PrivateKeyPath = Join-Path $PSScriptRoot "private\license-signing-key.json"
}

function ConvertTo-Base64Url([byte[]]$Bytes) {
    return ([Convert]::ToBase64String($Bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

Write-Host "=== [1/4] Running Automated Security & DB Tests ===" -ForegroundColor Cyan
$TestsProj = Join-Path $RepoRoot "tests\UniStayDesktop.Tests\UniStayDesktop.Tests.csproj"
if (Test-Path $TestsProj) {
    dotnet test $TestsProj -c Release
    if ($LASTEXITCODE -ne 0) { throw "Automated tests failed. Release aborted." }
}

Write-Host "=== [2/4] Publishing Sổ Trọ v$Version (win-x64 SingleFile) ===" -ForegroundColor Cyan
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }

dotnet publish $DesktopProj -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:AssemblyVersion="$Version.0" -p:FileVersion="$Version.0" `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

# Không đóng gói dữ liệu SQLite cục bộ vào gói phát hành
Get-ChildItem -Path $PublishDir -Filter "*.db*" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "=== [3/4] Packaging release archive (.zip) ===" -ForegroundColor Cyan
$ArtifactPath = Join-Path $ReleasesDir "SoTro-v$Version-win-x64.zip"
if (Test-Path $ArtifactPath) { Remove-Item -Force $ArtifactPath }
Compress-Archive -Path "$PublishDir\*" -DestinationPath $ArtifactPath

Write-Host "=== [4/4] Generating & Signing releases/update.json ===" -ForegroundColor Cyan
$Sha256 = (Get-FileHash -Path $ArtifactPath -Algorithm SHA256).Hash.ToUpperInvariant()
$FileName = Split-Path -Leaf $ArtifactPath
$ManifestPath = Join-Path $ReleasesDir "update.json"

$Signature = ""
if (Test-Path $PrivateKeyPath) {
    $keyData = Get-Content -Path $PrivateKeyPath -Raw | ConvertFrom-Json
    $ecParams = New-Object System.Security.Cryptography.ECParameters
    $ecParams.Curve = [System.Security.Cryptography.ECCurve+NamedCurves]::nistP256
    $qPoint = New-Object System.Security.Cryptography.ECPoint
    $qPoint.X = [Convert]::FromBase64String($keyData.x)
    $qPoint.Y = [Convert]::FromBase64String($keyData.y)
    $ecParams.Q = $qPoint
    $ecParams.D = [Convert]::FromBase64String($keyData.d)

    $mandatoryStr = if ($Mandatory) { "true" } else { "false" }
    $payloadBytes = [System.Text.Encoding]::UTF8.GetBytes("$Version|$Sha256|$mandatoryStr")
    $ecdsa = [System.Security.Cryptography.ECDsa]::Create($ecParams)
    try {
        $sigBytes = $ecdsa.SignData($payloadBytes, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
        $Signature = ConvertTo-Base64Url $sigBytes
    } finally {
        $ecdsa.Dispose()
    }
    Write-Host "Manifest đã được ký số ECDSA P-256." -ForegroundColor Green
} else {
    Write-Host "CẢNH BÁO: Không tìm thấy khóa riêng tư '$PrivateKeyPath' — update.json chưa có chữ ký số!" -ForegroundColor Yellow
}

$WinUrl = if ($DownloadBaseUrl -and $DownloadBaseUrl -ne "relative") { "$($DownloadBaseUrl.TrimEnd('/'))/$FileName" } else { $FileName }
$ManifestObj = [ordered]@{
    version        = $Version
    releaseNotes   = $ReleaseNotes
    mandatory      = [bool]$Mandatory
    winDownloadUrl = $WinUrl
    winSha256      = $Sha256
    downloadUrl    = $WinUrl
    sha256         = $Sha256
    signature      = $Signature
}
$ManifestJson = $ManifestObj | ConvertTo-Json -Depth 3
[System.IO.File]::WriteAllText($ManifestPath, $ManifestJson, (New-Object System.Text.UTF8Encoding($false)))

$SizeMb = [Math]::Round((Get-Item $ArtifactPath).Length / 1MB, 2)
Write-Host "DONE! Windows package: $ArtifactPath ($SizeMb MB)" -ForegroundColor Green
Write-Host "Manifest:              $ManifestPath" -ForegroundColor Green
Write-Host "SHA-256:               $Sha256" -ForegroundColor Green

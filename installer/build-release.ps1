param(
    [string]$Version = "1.0.1",
    [string]$DownloadBaseUrl = "relative",
    [string]$ReleaseNotes = "Cập nhật tính năng mới và tối ưu hiệu năng UniStay Desktop.",
    [switch]$Mandatory
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$DesktopProj = Join-Path $RepoRoot "UniStayDesktop.csproj"
$PublishDir = Join-Path $RepoRoot "publish\win-x64"
$ReleasesDir = Join-Path $RepoRoot "releases"

New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

Write-Host "=== [1/3] Publishing UniStay Desktop v$Version (win-x64 SingleFile) ===" -ForegroundColor Cyan
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }

dotnet publish $DesktopProj -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:AssemblyVersion="$Version.0" -p:FileVersion="$Version.0" `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

# Không đóng gói dữ liệu SQLite cục bộ vào gói phát hành
Get-ChildItem -Path $PublishDir -Filter "*.db*" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "=== [2/3] Packaging release archive (.zip) ===" -ForegroundColor Cyan
$ArtifactPath = Join-Path $ReleasesDir "UniStayDesktop-v$Version-win-x64.zip"
if (Test-Path $ArtifactPath) { Remove-Item -Force $ArtifactPath }
Compress-Archive -Path "$PublishDir\*" -DestinationPath $ArtifactPath

Write-Host "=== [3/3] Generating releases/update.json ===" -ForegroundColor Cyan
$Sha256 = (Get-FileHash -Path $ArtifactPath -Algorithm SHA256).Hash
$FileName = Split-Path -Leaf $ArtifactPath
$ManifestPath = Join-Path $ReleasesDir "update.json"

$WinUrl = if ($DownloadBaseUrl -and $DownloadBaseUrl -ne "relative") { "$($DownloadBaseUrl.TrimEnd('/'))/$FileName" } else { $FileName }
$ManifestObj = [ordered]@{
    version        = $Version
    releaseNotes   = $ReleaseNotes
    mandatory      = [bool]$Mandatory
    winDownloadUrl = $WinUrl
    winSha256      = $Sha256
    downloadUrl    = $WinUrl
    sha256         = $Sha256
}
$ManifestJson = $ManifestObj | ConvertTo-Json -Depth 3
[System.IO.File]::WriteAllText($ManifestPath, $ManifestJson, (New-Object System.Text.UTF8Encoding($false)))

$SizeMb = [Math]::Round((Get-Item $ArtifactPath).Length / 1MB, 2)
Write-Host "DONE! Windows package: $ArtifactPath ($SizeMb MB)" -ForegroundColor Green
Write-Host "Manifest:              $ManifestPath" -ForegroundColor Green
Write-Host "SHA-256:               $Sha256" -ForegroundColor Green


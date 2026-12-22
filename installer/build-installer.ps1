param(
    [string]$Version = "1.2.0"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$PublishDir = Join-Path $RepoRoot "publish\win-x64"
$IssPath = Join-Path $PSScriptRoot "SoTro.iss"

$Iscc = @(
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $Iscc) {
    Write-Host "Chưa tìm thấy Inno Setup 6 (ISCC.exe)." -ForegroundColor Yellow
    Write-Host "Hãy cài nhanh bằng lệnh: winget install JRSoftware.InnoSetup" -ForegroundColor Cyan
    exit 1
}

Write-Host "=== [1/2] Publishing Sổ Trọ v$Version (win-x64) ===" -ForegroundColor Cyan
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }
dotnet publish (Join-Path $RepoRoot "UniStayDesktop.csproj") -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:AssemblyVersion="$Version.0" -p:FileVersion="$Version.0" `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

Get-ChildItem -Path $PublishDir -Filter "*.db*" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "=== [2/2] Building Commercial Setup (.exe) with Inno Setup ===" -ForegroundColor Cyan
& $Iscc "/DMyAppVersion=$Version" $IssPath
if ($LASTEXITCODE -ne 0) { throw "Inno Setup build failed." }

Write-Host "DONE! Installer: $(Join-Path $RepoRoot "releases\SoTro-Setup-v$Version.exe")" -ForegroundColor Green


# Script đóng gói UniStayDesktop thành bản chạy độc lập (Windows x64, không cần cài .NET SDK)
$outDir = ".\publish\UniStayDesktop-win-x64"
Write-Host "Đang đóng gói UniStayDesktop ra $outDir ..." -ForegroundColor Cyan

dotnet publish .\UniStayDesktop.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o $outDir

if ($LASTEXITCODE -eq 0) {
  Write-Host "`n✓ Đóng gói thành công! File chạy nằm tại: $outDir\UniStayDesktop.exe" -ForegroundColor Green
} else {
  Write-Host "`n✗ Đóng gói thất bại. Vui lòng đóng UniStayDesktop.exe nếu đang mở rồi thử lại." -ForegroundColor Red
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace UniStayDesktop.Services;

public sealed record UpdatePolicyConfig(
    string FeedUrl,
    bool AutoCheckOnStartup = true,
    bool ForceMandatory = false);

public sealed record UpdateManifest(
    string Version,
    string ReleaseNotes,
    bool Mandatory,
    string? WinDownloadUrl,
    string? WinSha256,
    string? LegacyDownloadUrl = null,
    string? LegacySha256 = null);

public sealed record UpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseNotes,
    bool IsMandatory,
    string? PackageSource,
    string? ExpectedSha256,
    string? ErrorMessage = null);

public sealed record UpdateDownloadProgress(
    long BytesReceived,
    long TotalBytes,
    string StatusText)
{
    public double Percent => TotalBytes > 0 ? Math.Min(100.0, BytesReceived * 100.0 / TotalBytes) : 0;
}

public sealed class AutoUpdateService
{
    public static AutoUpdateService Shared { get; } = new();

    private readonly HttpClient _httpClient;
    private readonly string _configPath;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public AutoUpdateService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "UniStayDesktop");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "update_policy.json");
    }

    public static string GetCurrentAppVersion()
    {
        var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
        {
            var plusIdx = infoVer.IndexOf('+');
            return plusIdx > 0 ? infoVer[..plusIdx] : infoVer;
        }
        var ver = asm.GetName().Version;
        return ver is not null ? $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}" : "1.0.0";
    }

    public UpdatePolicyConfig LoadConfig()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath, Encoding.UTF8);
                var cfg = JsonSerializer.Deserialize<UpdatePolicyConfig>(json, JsonOpts);
                if (cfg is not null)
                    return cfg;
            }
        }
        catch
        {
        }
        return new UpdatePolicyConfig(string.Empty, AutoCheckOnStartup: true, ForceMandatory: false);
    }

    public void SaveConfig(UpdatePolicyConfig config)
    {
        var json = JsonSerializer.Serialize(config, JsonOpts);
        File.WriteAllText(_configPath, json, new UTF8Encoding(false));
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(
        string feedUrl,
        string? currentVersionOverride = null,
        bool policyForceMandatory = false,
        CancellationToken cancellationToken = default)
    {
        var currentVer = string.IsNullOrWhiteSpace(currentVersionOverride)
            ? GetCurrentAppVersion()
            : currentVersionOverride.Trim();

        if (string.IsNullOrWhiteSpace(feedUrl))
            return new UpdateCheckResult(false, false, currentVer, currentVer, string.Empty, false, null, null,
                "Chưa cấu hình địa chỉ nguồn cập nhật (update.json).");

        try
        {
            var trimmedFeed = feedUrl.Trim();
            string rawJson;
            if (IsHttpUrl(trimmedFeed))
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, trimmedFeed);
                req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
                req.Headers.TryAddWithoutValidation("Pragma", "no-cache");
                using var resp = await _httpClient.SendAsync(req, cancellationToken);
                resp.EnsureSuccessStatusCode();
                rawJson = await resp.Content.ReadAsStringAsync(cancellationToken);
            }
            else
            {
                // Hỗ trợ đường dẫn mạng LAN (\\server\share\update.json) hoặc thư mục cục bộ chứa update.json
                var manifestPath = Directory.Exists(trimmedFeed)
                    ? Path.Combine(trimmedFeed, "update.json")
                    : trimmedFeed;
                if (!File.Exists(manifestPath))
                    return new UpdateCheckResult(false, false, currentVer, currentVer, string.Empty, false, null, null,
                        $"Không tìm thấy tệp manifest: {manifestPath}");
                rawJson = await File.ReadAllTextAsync(manifestPath, Encoding.UTF8, cancellationToken);
                trimmedFeed = manifestPath;
            }

            var manifest = ParseManifest(rawJson);
            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Version))
                return new UpdateCheckResult(false, false, currentVer, currentVer, string.Empty, false, null, null,
                    "Định dạng update.json không hợp lệ (thiếu trường version).");

            var rawPkg = manifest.WinDownloadUrl ?? manifest.LegacyDownloadUrl;
            var expectedHash = manifest.WinSha256 ?? manifest.LegacySha256;
            var resolvedPkg = ResolvePackageSource(trimmedFeed, rawPkg);
            var isNewer = CompareVersions(manifest.Version, currentVer) > 0;
            var mandatory = manifest.Mandatory || policyForceMandatory;

            return new UpdateCheckResult(
                Success: true,
                UpdateAvailable: isNewer,
                CurrentVersion: currentVer,
                LatestVersion: manifest.Version.Trim(),
                ReleaseNotes: manifest.ReleaseNotes ?? string.Empty,
                IsMandatory: mandatory,
                PackageSource: resolvedPkg,
                ExpectedSha256: expectedHash?.Trim());
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, false, currentVer, currentVer, string.Empty, false, null, null, ex.Message);
        }
    }

    public async Task<string> DownloadAndVerifyPackageAsync(
        UpdateCheckResult checkResult,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(checkResult.PackageSource))
            throw new InvalidOperationException("Manifest không có đường dẫn gói cài đặt Windows (.zip hoặc .exe).");

        var source = checkResult.PackageSource.Trim();
        var tempDir = Path.Combine(Path.GetTempPath(), $"UniStayDesktop_Update_{SanitizeFileName(checkResult.LatestVersion)}");
        Directory.CreateDirectory(tempDir);

        var fileName = ExtractFileName(source, $"UniStayDesktop-v{SanitizeFileName(checkResult.LatestVersion)}-win-x64.zip");
        var destPath = Path.Combine(tempDir, fileName);

        if (IsHttpUrl(source))
        {
            progress?.Report(new UpdateDownloadProgress(0, 0, $"Đang kết nối tới {source}..."));
            using var resp = await _httpClient.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            resp.EnsureSuccessStatusCode();
            var totalBytes = resp.Content.Headers.ContentLength ?? 0;

            await using var inStream = await resp.Content.ReadAsStreamAsync(cancellationToken);
            await using var outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            await CopyWithProgressAsync(inStream, outStream, totalBytes, progress, cancellationToken);
        }
        else
        {
            if (!File.Exists(source))
                throw new FileNotFoundException($"Không tìm thấy gói cập nhật tại mạng LAN / ổ đĩa: {source}", source);

            var totalBytes = new FileInfo(source).Length;
            await using var inStream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
            await using var outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            await CopyWithProgressAsync(inStream, outStream, totalBytes, progress, cancellationToken);
        }

        // Kiểm tra toàn vẹn mã băm SHA-256
        if (!string.IsNullOrWhiteSpace(checkResult.ExpectedSha256))
        {
            progress?.Report(new UpdateDownloadProgress(1, 1, "Đang kiểm tra toàn vẹn mã SHA-256..."));
            var actualHash = await ComputeFileSha256Async(destPath, cancellationToken);
            if (!string.Equals(actualHash, checkResult.ExpectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(destPath); } catch { }
                throw new InvalidOperationException(
                    $"Xác thực SHA-256 thất bại! Gói tải về có thể đã bị hỏng.\nMong đợi: {checkResult.ExpectedSha256}\nThực tế:   {actualHash}");
            }
        }

        progress?.Report(new UpdateDownloadProgress(1, 1, "Đã xác thực gói cập nhật thành công. Chuẩn bị cài đặt..."));
        return destPath;
    }

    public static (bool Launched, string Message) LaunchUpdaterAndApply(string packagePath, Action requestAppExit)
    {
        if (!File.Exists(packagePath))
            return (false, $"Không tìm thấy tệp cập nhật: {packagePath}");

        var pid = Environment.ProcessId;
        var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var currentExe = Environment.ProcessPath ?? Path.Combine(installDir, "UniStayDesktop.exe");

        var ext = Path.GetExtension(packagePath).ToLowerInvariant();
        if (ext == ".exe")
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = packagePath,
                Arguments = "/VERYSILENT /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
                UseShellExecute = true
            });
            requestAppExit();
            return (true, "Đã khởi chạy trình cài đặt Windows. Ứng dụng sẽ tự khởi động lại.");
        }

        if (ext == ".zip")
        {
            var needsElevation = !HasDirectoryWriteAccess(installDir);
            var scriptPath = Path.Combine(Path.GetTempPath(), $"unistay_updater_{Guid.NewGuid():N}.ps1");
            var stageDir = Path.Combine(Path.GetTempPath(), $"unistay_stage_{Guid.NewGuid():N}");

            var script = $$"""
                $ErrorActionPreference = 'Stop'
                $targetPid = {{pid}}
                $zipPath = '{{EscapePs(packagePath)}}'
                $stageDir = '{{EscapePs(stageDir)}}'
                $installDir = '{{EscapePs(installDir)}}'
                $exePath = '{{EscapePs(currentExe)}}'

                for ($i = 0; $i -lt 40; $i++) {
                    if (-not (Get-Process -Id $targetPid -ErrorAction SilentlyContinue)) { break }
                    Start-Sleep -Milliseconds 300
                }

                if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
                Expand-Archive -Path $zipPath -DestinationPath $stageDir -Force

                $sourceRoot = $stageDir
                $entries = Get-ChildItem -Path $stageDir
                if ($entries.Count -eq 1 -and $entries[0].PSIsContainer) {
                    $sourceRoot = $entries[0].FullName
                }

                Get-ChildItem -Path $sourceRoot -Recurse | ForEach-Object {
                    $rel = $_.FullName.Substring($sourceRoot.Length).TrimStart('\', '/')
                    # Bảo vệ tuyệt đối dữ liệu SQLite của chủ nhà trọ
                    if ($rel -match '\.(db|db-wal|db-shm)$') { return }
                    $dest = Join-Path $installDir $rel
                    if ($_.PSIsContainer) {
                        if (-not (Test-Path $dest)) { New-Item -ItemType Directory -Path $dest -Force | Out-Null }
                    } else {
                        $destDir = Split-Path -Parent $dest
                        if (-not (Test-Path $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }
                        for ($retry = 0; $retry -lt 8; $retry++) {
                            try {
                                Copy-Item -Path $_.FullName -Destination $dest -Force
                                break
                            } catch {
                                Start-Sleep -Milliseconds 400
                            }
                        }
                    }
                }

                try { Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue } catch {}
                Start-Process -FilePath $exePath -WorkingDirectory $installDir
                """;

            File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            if (needsElevation)
                psi.Verb = "runas";

            Process.Start(psi);
            requestAppExit();
            return (true, "Đã khởi chạy tiến trình cập nhật. Ứng dụng sẽ tự động mở lại sau vài giây...");
        }

        return (false, $"Định dạng gói cập nhật không hỗ trợ: {ext} (chỉ hỗ trợ .zip hoặc .exe)");
    }

    public static UpdateManifest? ParseManifest(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string? GetStr(params string[] names)
        {
            foreach (var n in names)
            {
                foreach (var prop in root.EnumerateObject())
                {
                    if (string.Equals(prop.Name, n, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
                        return prop.Value.GetString();
                }
            }
            return null;
        }

        bool GetBool(params string[] names)
        {
            foreach (var n in names)
            {
                foreach (var prop in root.EnumerateObject())
                {
                    if (string.Equals(prop.Name, n, StringComparison.OrdinalIgnoreCase))
                    {
                        if (prop.Value.ValueKind == JsonValueKind.True) return true;
                        if (prop.Value.ValueKind == JsonValueKind.False) return false;
                    }
                }
            }
            return false;
        }

        var version = GetStr("version");
        if (string.IsNullOrWhiteSpace(version))
            return null;

        return new UpdateManifest(
            Version: version.Trim(),
            ReleaseNotes: GetStr("releaseNotes", "notes") ?? string.Empty,
            Mandatory: GetBool("mandatory", "forceUpdate"),
            WinDownloadUrl: GetStr("winDownloadUrl", "windowsUrl"),
            WinSha256: GetStr("winSha256", "windowsSha256"),
            LegacyDownloadUrl: GetStr("downloadUrl"),
            LegacySha256: GetStr("sha256"));
    }

    public static string? ResolvePackageSource(string feedLocation, string? rawPackageLocation)
    {
        if (string.IsNullOrWhiteSpace(rawPackageLocation))
            return null;

        var pkg = rawPackageLocation.Trim();
        if (IsHttpUrl(pkg) || Path.IsPathRooted(pkg) || pkg.StartsWith(@"\\", StringComparison.Ordinal))
            return pkg;

        if (IsHttpUrl(feedLocation))
        {
            if (Uri.TryCreate(feedLocation, UriKind.Absolute, out var baseUri) &&
                Uri.TryCreate(baseUri, pkg, out var combined))
                return combined.ToString();
            return pkg;
        }

        var baseDir = Path.GetDirectoryName(feedLocation);
        return string.IsNullOrWhiteSpace(baseDir) ? pkg : Path.Combine(baseDir, pkg);
    }

    public static int CompareVersions(string a, string b)
    {
        static int[] ParseParts(string v)
        {
            var clean = (v ?? string.Empty).Trim().TrimStart('v', 'V');
            var dash = clean.IndexOf('-');
            if (dash > 0) clean = clean[..dash];
            return clean.Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => int.TryParse(p, out var n) ? n : 0)
                .ToArray();
        }

        var pa = ParseParts(a);
        var pb = ParseParts(b);
        var len = Math.Max(pa.Length, pb.Length);
        for (var i = 0; i < len; i++)
        {
            var va = i < pa.Length ? pa[i] : 0;
            var vb = i < pb.Length ? pb[i] : 0;
            if (va != vb) return va.CompareTo(vb);
        }
        return 0;
    }

    public static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, cancellationToken);
        return Convert.ToHexString(hash);
    }

    private static async Task CopyWithProgressAsync(
        Stream source,
        Stream destination,
        long totalBytes,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[65536];
        long received = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            if (received % (256 * 1024) < 65536 || received == totalBytes)
            {
                var status = totalBytes > 0
                    ? $"Đang tải xuống: {FormatBytes(received)} / {FormatBytes(totalBytes)} ({received * 100.0 / totalBytes:F0}%)"
                    : $"Đang tải xuống: {FormatBytes(received)}...";
                progress?.Report(new UpdateDownloadProgress(received, totalBytes, status));
            }
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
        if (bytes >= 1024L * 1024L) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        if (bytes >= 1024L) return $"{bytes / 1024.0:F0} KB";
        return $"{bytes} B";
    }

    private static bool IsHttpUrl(string value) =>
        value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static bool HasDirectoryWriteAccess(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".write_probe_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string EscapePs(string s) => s.Replace("'", "''");

    private static string SanitizeFileName(string s) =>
        string.Concat((s ?? "latest").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private static string ExtractFileName(string source, string fallback)
    {
        try
        {
            if (IsHttpUrl(source) && Uri.TryCreate(source, UriKind.Absolute, out var uri))
            {
                var name = Path.GetFileName(uri.LocalPath);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            var localName = Path.GetFileName(source);
            if (!string.IsNullOrWhiteSpace(localName)) return localName;
        }
        catch
        {
        }
        return fallback;
    }
}


using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using UniStayDesktop.Data;

namespace UniStayDesktop.Services;

public class AutoBackupConfig
{
    public bool Enabled { get; set; } = true;
    public string BackupFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "SoTro_AutoBackups");
    public int MaxRetainedFiles { get; set; } = 14;
    public DateTime? LastBackupAt { get; set; }
}

public static class AutoBackupService
{
    private const long MinFreeDiskBytes = 10L * 1024 * 1024; // 10 MB tối thiểu

    private static string ConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoTro",
        "backup-config.json");

    public static AutoBackupConfig LoadConfig()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AutoBackupConfig>(json);
                if (cfg != null) return cfg;
            }
        }
        catch { }
        return new AutoBackupConfig();
    }

    public static void SaveConfig(AutoBackupConfig config)
    {
        try
        {
            var dir = Path.GetDirectoryName(ConfigPath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static bool RunBackupNow(
        out string savedPath,
        out string error,
        string? targetFolderOverride = null,
        string? label = null)
    {
        savedPath = string.Empty;
        error = string.Empty;

        try
        {
            if (!File.Exists(AppDbContext.DbPath))
            {
                error = "Không tìm thấy tệp cơ sở dữ liệu nguồn để sao lưu.";
                return false;
            }

            var cfg = LoadConfig();
            string folder = !string.IsNullOrWhiteSpace(targetFolderOverride)
                ? targetFolderOverride.Trim()
                : (string.IsNullOrWhiteSpace(cfg.BackupFolder)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SoTro_AutoBackups")
                    : cfg.BackupFolder.Trim());

            Directory.CreateDirectory(folder);

            // Kiểm tra dung lượng trống ổ đĩa
            long dbSize = new FileInfo(AppDbContext.DbPath).Length;
            long requiredBytes = Math.Max(dbSize * 2, MinFreeDiskBytes);
            if (!HasEnoughDiskSpace(folder, requiredBytes, out long availableBytes))
            {
                error = $"Ổ đĩa lưu backup không đủ dung lượng (còn {availableBytes / (1024 * 1024)} MB, cần tối thiểu {requiredBytes / (1024 * 1024)} MB).";
                return false;
            }

            string appVer = AutoUpdateService.GetCurrentAppVersion().Replace('.', '_');
            string prefix = string.IsNullOrWhiteSpace(label) ? "AutoBackup" : SanitizeLabel(label);
            string fileName = $"SoTro_{prefix}_v{appVer}_{DateTime.Now:yyyyMMdd_HHmmss}.db";
            savedPath = Path.Combine(folder, fileName);
            string tempPath = savedPath + ".tmp";

            if (File.Exists(tempPath)) File.Delete(tempPath);

            // Online SQLite Backup API — atomic, lock-safe (Pooling=false để nhả handle tệp tạm ngay lập tức)
            var srcCsb = new SqliteConnectionStringBuilder { DataSource = AppDbContext.DbPath, Pooling = false };
            var dstCsb = new SqliteConnectionStringBuilder { DataSource = tempPath, Pooling = false };
            using (var srcConn = new SqliteConnection(srcCsb.ToString()))
            using (var dstConn = new SqliteConnection(dstCsb.ToString()))
            {
                srcConn.Open();
                dstConn.Open();
                srcConn.BackupDatabase(dstConn);
            }

            // Xác minh toàn vẹn tệp sao lưu trước khi hoàn tất
            if (!DatabaseMigrator.CheckIntegrity(tempPath, out string integrityErr))
            {
                try { File.Delete(tempPath); } catch { }
                error = $"Bản sao lưu không đạt kiểm tra toàn vẹn SQLite: {integrityErr}";
                savedPath = string.Empty;
                return false;
            }

            File.Move(tempPath, savedPath, overwrite: true);

            // Chỉ dọn dẹp các bản AutoBackup cũ, KHÔNG BAO GIỜ xóa bản cuối cùng còn hợp lệ
            if (string.IsNullOrWhiteSpace(label) && string.IsNullOrWhiteSpace(targetFolderOverride))
            {
                int maxKeep = Math.Max(3, cfg.MaxRetainedFiles);
                var autoFiles = new DirectoryInfo(folder)
                    .GetFiles("SoTro_AutoBackup_*.db")
                    .OrderByDescending(f => f.CreationTimeUtc)
                    .ToList();

                if (autoFiles.Count > maxKeep)
                {
                    foreach (var old in autoFiles.Skip(maxKeep))
                    {
                        try { old.Delete(); } catch { }
                    }
                }

                cfg.LastBackupAt = DateTime.Now;
                SaveConfig(cfg);
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            savedPath = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// Khôi phục CSDL an toàn: xác thực quyền -> kiểm tra tệp & integrity & schema version ->
    /// tạo bản dự phòng cho DB hiện tại -> khôi phục -> xác minh lại -> rollback nếu lỗi.
    /// </summary>
    public static bool RestoreDatabase(
        string backupFilePath,
        out string safetyBackupPath,
        out string error,
        string? safetyBackupFolderOverride = null)
    {
        safetyBackupPath = string.Empty;
        error = string.Empty;

        if (SessionService.IsAuthenticated && !SessionService.HasPermission(AppPermission.BackupRestore))
        {
            error = "Bạn không có quyền khôi phục cơ sở dữ liệu.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(backupFilePath) || !File.Exists(backupFilePath))
        {
            error = "Không tìm thấy tệp sao lưu đã chọn.";
            return false;
        }

        if (!DatabaseMigrator.CheckIntegrity(backupFilePath, out string integrityErr))
        {
            error = $"Tệp sao lưu không hợp lệ hoặc bị hỏng (PRAGMA integrity_check: {integrityErr}).";
            return false;
        }

        if (!DatabaseMigrator.HasCoreTables(backupFilePath))
        {
            error = "Tệp sao lưu không phải cơ sở dữ liệu Sổ Trọ hợp lệ (thiếu bảng Properties/Rooms).";
            return false;
        }

        int backupSchemaVer = DatabaseMigrator.GetSchemaVersion(backupFilePath);
        if (backupSchemaVer > DatabaseMigrator.LatestSchemaVersion)
        {
            error = $"Tệp sao lưu thuộc phiên bản schema mới hơn (v{backupSchemaVer} > v{DatabaseMigrator.LatestSchemaVersion}). Vui lòng cập nhật ứng dụng trước khi khôi phục.";
            return false;
        }

        // Tạo bản dự phòng cho DB hiện tại trước khi ghi đè
        if (File.Exists(AppDbContext.DbPath))
        {
            if (!RunBackupNow(out safetyBackupPath, out string bkErr, safetyBackupFolderOverride, label: "PreRestore"))
            {
                error = $"Không thể tạo bản dự phòng an toàn trước khi khôi phục: {bkErr}";
                return false;
            }
        }

        try
        {
            SqliteConnection.ClearAllPools();

            string dbPath = AppDbContext.DbPath;
            string? dbDir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrEmpty(dbDir))
                Directory.CreateDirectory(dbDir);

            // Xóa file WAL/SHM cũ nếu tồn tại để tránh xung đột trang dữ liệu
            TryDeleteFile(dbPath + "-wal");
            TryDeleteFile(dbPath + "-shm");

            File.Copy(backupFilePath, dbPath, overwrite: true);

            if (!DatabaseMigrator.CheckIntegrity(dbPath, out string postErr))
            {
                // Tự động rollback về bản dự phòng nếu tệp sau khôi phục lỗi
                if (!string.IsNullOrEmpty(safetyBackupPath) && File.Exists(safetyBackupPath))
                {
                    SqliteConnection.ClearAllPools();
                    File.Copy(safetyBackupPath, dbPath, overwrite: true);
                }
                error = $"Khôi phục thất bại khi kiểm tra toàn vẹn sau ghi ({postErr}). Đã tự động hoàn tác về dữ liệu cũ.";
                return false;
            }

            AuditService.Log(
                "Khôi phục CSDL",
                Path.GetFileName(backupFilePath),
                string.IsNullOrEmpty(safetyBackupPath)
                    ? "Khôi phục thành công"
                    : $"Khôi phục thành công · Bản dự phòng cũ: {Path.GetFileName(safetyBackupPath)}");
            return true;
        }
        catch (Exception ex)
        {
            // Rollback về bản dự phòng nếu có sự cố
            if (!string.IsNullOrEmpty(safetyBackupPath) && File.Exists(safetyBackupPath))
            {
                try
                {
                    SqliteConnection.ClearAllPools();
                    File.Copy(safetyBackupPath, AppDbContext.DbPath, overwrite: true);
                }
                catch { }
            }
            error = $"Lỗi khôi phục CSDL: {ex.Message}";
            return false;
        }
    }

    public static void RunOnAppExitIfEnabled()
    {
        try
        {
            var cfg = LoadConfig();
            if (!cfg.Enabled) return;
            RunBackupNow(out _, out _);
        }
        catch { }
    }

    private static bool HasEnoughDiskSpace(string folderPath, long requiredBytes, out long availableBytes)
    {
        availableBytes = long.MaxValue;
        try
        {
            string? root = Path.GetPathRoot(Path.GetFullPath(folderPath));
            if (string.IsNullOrEmpty(root)) return true;
            var drive = new DriveInfo(root);
            if (!drive.IsReady) return true;
            availableBytes = drive.AvailableFreeSpace;
            return availableBytes >= requiredBytes;
        }
        catch
        {
            return true; // UNC / virtual path
        }
    }

    private static string SanitizeLabel(string label)
        => string.Concat(label.Trim().Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'));

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

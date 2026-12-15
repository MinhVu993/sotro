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

    public static bool RunBackupNow(out string savedPath, out string error)
    {
        savedPath = string.Empty;
        error = string.Empty;
        try
        {
            var cfg = LoadConfig();
            string folder = string.IsNullOrWhiteSpace(cfg.BackupFolder)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SoTro_AutoBackups")
                : cfg.BackupFolder.Trim();

            Directory.CreateDirectory(folder);
            string fileName = $"SoTro_AutoBackup_{DateTime.Now:yyyyMMdd_HHmmss}.db";
            savedPath = Path.Combine(folder, fileName);

            // Online SQLite Backup API — atomic, lock-safe, zero SQL string interpolation
            using (var srcConn = new SqliteConnection($"Data Source={AppDbContext.DbPath}"))
            using (var dstConn = new SqliteConnection($"Data Source={savedPath}"))
            {
                srcConn.Open();
                dstConn.Open();
                srcConn.BackupDatabase(dstConn);
            }

            // Prune older auto-backups exceeding MaxRetainedFiles
            int maxKeep = Math.Max(3, cfg.MaxRetainedFiles);
            var oldFiles = new DirectoryInfo(folder)
                .GetFiles("SoTro_AutoBackup_*.db")
                .OrderByDescending(f => f.CreationTimeUtc)
                .Skip(maxKeep)
                .ToList();

            foreach (var old in oldFiles)
            {
                try { old.Delete(); } catch { }
            }

            cfg.LastBackupAt = DateTime.Now;
            SaveConfig(cfg);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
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
}


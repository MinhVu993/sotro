using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using Xunit;

namespace UniStayDesktop.Tests;

[CollectionDefinition("DatabaseSequential", DisableParallelization = true)]
public class DatabaseSequentialCollection { }

[Collection("DatabaseSequential")]
public class DatabaseAndBackupTests : IDisposable
{
    private readonly string _tempRoot;

    public DatabaseAndBackupTests()
    {
        DatabaseSecurityService.InitializeProvider();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"SoTro_Tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        SessionService.EndSession();
    }

    public void Dispose()
    {
        AppDbContext.CustomDbPathOverride = null;
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    [Fact]
    public void EnsureDatabaseLocationReady_MigratesLegacyDbSafelyAndKeepsOriginal()
    {
        string legacyPath = Path.Combine(_tempRoot, "legacy_install", "unistay.db");
        string targetPath = Path.Combine(_tempRoot, "localappdata", "Data", "unistay.db");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyPath)!);

        using (var conn = new SqliteConnection($"Data Source={legacyPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE Properties (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL); INSERT INTO Properties (Name) VALUES ('Nhà trọ Cũ');";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        bool migrated = DbSeeder.EnsureDatabaseLocationReady(legacyPath, targetPath);

        Assert.True(migrated);
        Assert.True(File.Exists(targetPath));
        Assert.True(File.Exists(legacyPath)); // Bản cũ được giữ nguyên làm dự phòng
        Assert.True(DatabaseMigrator.CheckIntegrity(targetPath, out _));

        // Gọi lại lần 2 không ghi đè
        Assert.False(DbSeeder.EnsureDatabaseLocationReady(legacyPath, targetPath));
    }

    [Fact]
    public void DatabaseMigrator_UpgradesLegacySchemaTransactionallyAndIsIdempotent()
    {
        string dbPath = Path.Combine(_tempRoot, "legacy_v0.db");
        string backupDir = Path.Combine(_tempRoot, "backups");
        Directory.CreateDirectory(backupDir);

        // Giả lập DB cũ từ phiên bản v1.0 sơ khai thiếu nhiều cột & bảng
        using (var conn = new SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE Properties (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL);
                CREATE TABLE Rooms (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, Name TEXT NOT NULL);
                CREATE TABLE Tenants (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, FullName TEXT NOT NULL, IsDeleted INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE MeterReadings (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, Period TEXT NOT NULL);
                CREATE TABLE Invoices (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, Period TEXT NOT NULL);
                CREATE TABLE StaffMembers (Id INTEGER PRIMARY KEY AUTOINCREMENT, FullName TEXT NOT NULL, Phone TEXT NOT NULL, Role TEXT NOT NULL);
                INSERT INTO Properties (Name) VALUES ('Nhà trọ Đời Đầu');
                INSERT INTO StaffMembers (FullName, Phone, Role) VALUES ('Chủ cũ', '0901000111', 'Quản lý');
            ";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        AppDbContext.CustomDbPathOverride = dbPath;

        var res1 = DatabaseMigrator.RunMigrations(dbPath, () =>
            AutoBackupService.RunBackupNow(out string p, out _, targetFolderOverride: backupDir, label: "PreMigration") ? p : null);

        Assert.Equal(0, res1.PreviousVersion);
        Assert.Equal(DatabaseMigrator.LatestSchemaVersion, res1.CurrentVersion);
        Assert.Equal(DatabaseMigrator.LatestSchemaVersion, res1.AppliedCount);
        Assert.True(res1.IntegrityOk);
        Assert.False(string.IsNullOrEmpty(res1.BackupPath));
        Assert.True(File.Exists(res1.BackupPath));

        // Chạy lại lần 2 phải idempotent (0 migration mới)
        var res2 = DatabaseMigrator.RunMigrations(dbPath);
        Assert.Equal(0, res2.AppliedCount);
        Assert.Equal(DatabaseMigrator.LatestSchemaVersion, res2.CurrentVersion);
        Assert.True(res2.IntegrityOk);
    }

    [Fact]
    public void DbSeeder_Initialize_MigratesPlainTextPasswordsToPbkdf2()
    {
        string dbPath = Path.Combine(_tempRoot, "fresh_and_plaintext.db");
        AppDbContext.CustomDbPathOverride = dbPath;

        DbSeeder.Initialize();

        // Chèn thêm 1 nhân viên có mật khẩu plain-text giả lập DB cũ
        using (var db = new AppDbContext())
        {
            db.StaffMembers.Add(new StaffMember
            {
                FullName = "Nhân viên cũ",
                Phone = "0988777666",
                Password = "oldPlainPassword",
                Role = "Vận hành",
                AssignedProperties = "Nhà trọ Hoàng Gia",
                IsActive = true
            });
            db.SaveChanges();
        }

        // Chạy lại Initialize -> phải tự động hash mật khẩu plain-text
        DbSeeder.Initialize();

        using (var db = new AppDbContext())
        {
            var allStaff = db.StaffMembers.ToList();
            Assert.NotEmpty(allStaff);
            Assert.All(allStaff, s => Assert.True(PasswordHasher.IsHashed(s.Password)));

            var legacyStaff = allStaff.Single(s => s.Phone == "0988777666");
            Assert.True(PasswordHasher.VerifyPassword("oldPlainPassword", legacyStaff.Password));
            Assert.False(PasswordHasher.VerifyPassword("wrong", legacyStaff.Password));
        }
    }

    [Fact]
    public void BackupAndRestore_RoundTripPreservesDataAndCreatesSafetyBackup()
    {
        string dbPath = Path.Combine(_tempRoot, "live.db");
        string backupDir = Path.Combine(_tempRoot, "backups");
        string safetyDir = Path.Combine(_tempRoot, "safety");
        AppDbContext.CustomDbPathOverride = dbPath;

        DbSeeder.Initialize();

        // Thêm 1 cơ sở đánh dấu trước khi backup
        using (var db = new AppDbContext())
        {
            db.Properties.Add(new Property { Name = "Cơ sở Trước Backup", Code = "PRE" });
            db.SaveChanges();
        }

        bool bkOk = AutoBackupService.RunBackupNow(out string backupPath, out string bkErr, targetFolderOverride: backupDir, label: "TestManual");
        Assert.True(bkOk, bkErr);
        Assert.True(File.Exists(backupPath));
        Assert.True(DatabaseMigrator.CheckIntegrity(backupPath, out _));

        // Thay đổi dữ liệu trên DB chính sau khi backup
        using (var db = new AppDbContext())
        {
            db.Properties.Add(new Property { Name = "Cơ sở Phát Sinh Sau Backup", Code = "POST" });
            db.SaveChanges();
            Assert.Contains(db.Properties, p => p.Name == "Cơ sở Phát Sinh Sau Backup");
        }

        // Khôi phục từ bản backup
        bool restoreOk = AutoBackupService.RestoreDatabase(backupPath, out string safetyPath, out string restoreErr, safetyBackupFolderOverride: safetyDir);
        Assert.True(restoreOk, restoreErr);
        Assert.False(string.IsNullOrEmpty(safetyPath));
        Assert.True(File.Exists(safetyPath));

        using (var db = new AppDbContext())
        {
            Assert.Contains(db.Properties, p => p.Name == "Cơ sở Trước Backup");
            Assert.DoesNotContain(db.Properties, p => p.Name == "Cơ sở Phát Sinh Sau Backup");
        }
    }

    [Fact]
    public void RestoreDatabase_RejectsCorruptedFileWithoutTouchingLiveDb()
    {
        string dbPath = Path.Combine(_tempRoot, "live_safe.db");
        string corruptFile = Path.Combine(_tempRoot, "corrupt.db");
        AppDbContext.CustomDbPathOverride = dbPath;
        DbSeeder.Initialize();

        File.WriteAllText(corruptFile, "NOT_A_VALID_SQLITE_DATABASE_HEADER");

        bool restoreOk = AutoBackupService.RestoreDatabase(corruptFile, out _, out string err);

        Assert.False(restoreOk);
        Assert.Contains("không hợp lệ", err, StringComparison.OrdinalIgnoreCase);
        Assert.True(DatabaseMigrator.CheckIntegrity(dbPath, out _));
    }

    [Fact]
    public void RestoreDatabase_RejectsNewerSchemaVersion()
    {
        string dbPath = Path.Combine(_tempRoot, "live_cur.db");
        AppDbContext.CustomDbPathOverride = dbPath;
        DbSeeder.Initialize();

        string futureDir = Path.Combine(_tempRoot, "future");
        Assert.True(AutoBackupService.RunBackupNow(out string futureDb, out string bkErr, targetFolderOverride: futureDir, label: "Future"), bkErr);
        using (var conn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(futureDb, pooling: false)))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO SchemaVersions (Version, Name, AppliedAt, AppVersion) VALUES (999, 'FutureSchema', '2030-01-01', '9.9.9');";
            cmd.ExecuteNonQuery();
        }

        bool restoreOk = AutoBackupService.RestoreDatabase(futureDb, out _, out string err);

        Assert.False(restoreOk);
        Assert.Contains("schema mới hơn", err, StringComparison.OrdinalIgnoreCase);
    }
}

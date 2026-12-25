using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using Xunit;

namespace UniStayDesktop.Tests;

[Collection("DatabaseSequential")]
public class SqlCipherTests : IDisposable
{
    private readonly string _tempRoot;

    public SqlCipherTests()
    {
        DatabaseSecurityService.InitializeProvider();
        _tempRoot = Path.Combine(Path.GetTempPath(), $"SoTro_SqlCipherTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        SessionService.EndSession();
    }

    public void Dispose()
    {
        AppDbContext.CustomDbPathOverride = null;
        DatabaseSecurityService.CustomKeyOverride = null;
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    [Fact]
    public void CipherEngine_ReportsValidSqlCipherVersion()
    {
        string version = DatabaseSecurityService.GetCipherVersion();
        Assert.False(string.IsNullOrWhiteSpace(version), "PRAGMA cipher_version phải trả về phiên bản SQLCipher đang hoạt động.");
    }

    [Fact]
    public void NewDatabase_IsEncryptedOnDisk_AndBlocksPlainOrWrongKeyAccess()
    {
        string dbPath = Path.Combine(_tempRoot, "encrypted_new.db");
        AppDbContext.CustomDbPathOverride = dbPath;

        DbSeeder.Initialize();

        Assert.True(File.Exists(dbPath));
        Assert.False(DatabaseSecurityService.IsPlaintextSqliteFile(dbPath));
        Assert.True(DatabaseSecurityService.IsEncryptedAndReadable(dbPath, out string details), details);

        // Mở không có khóa -> phải thất bại khi đọc dữ liệu
        Assert.ThrowsAny<SqliteException>(() =>
        {
            using var plainConn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(dbPath, SqliteOpenMode.ReadOnly, pooling: false, encrypted: false));
            plainConn.Open();
            using var cmd = plainConn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Properties;";
            cmd.ExecuteScalar();
        });

        // Mở với khóa sai -> phải thất bại
        Assert.ThrowsAny<SqliteException>(() =>
        {
            using var wrongConn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(dbPath, SqliteOpenMode.ReadOnly, pooling: false, encrypted: true, keyOverride: "WRONG_KEY_123456"));
            wrongConn.Open();
            using var cmd = wrongConn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Properties;";
            cmd.ExecuteScalar();
        });
    }

    [Fact]
    public void ExistingPlaintextDb_IsAutomaticallyEncryptedInPlace_WithoutDataLoss()
    {
        string dbPath = Path.Combine(_tempRoot, "legacy_plain.db");

        // Tạo DB SQLite chưa mã hóa giống phiên bản cũ
        using (var plainConn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(dbPath, pooling: false, encrypted: false)))
        {
            plainConn.Open();
            using var cmd = plainConn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE Properties (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, Code TEXT NOT NULL DEFAULT 'NT', Address TEXT NOT NULL DEFAULT '', ElectricPricingMode TEXT NOT NULL DEFAULT 'Đơn giá cố định', ElectricUnitPrice TEXT NOT NULL DEFAULT '4000', WaterUnitPrice TEXT NOT NULL DEFAULT '100000', WifiFee TEXT NOT NULL DEFAULT '100000', TrashFee TEXT NOT NULL DEFAULT '30000', BankName TEXT NOT NULL DEFAULT '', BankAccountNumber TEXT NOT NULL DEFAULT '', BankAccountHolder TEXT NOT NULL DEFAULT '');
                CREATE TABLE Rooms (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, Name TEXT NOT NULL, Floor INTEGER NOT NULL DEFAULT 1, MonthlyRent TEXT NOT NULL DEFAULT '3000000', Deposit TEXT NOT NULL DEFAULT '3000000', AreaSqm REAL NOT NULL DEFAULT 20, MaxOccupants INTEGER NOT NULL DEFAULT 2, Status INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE Tenants (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, RoomId INTEGER NULL, FullName TEXT NOT NULL, Phone TEXT NOT NULL DEFAULT '', IdCardNumber TEXT NOT NULL DEFAULT '', OccupantsCount INTEGER NOT NULL DEFAULT 1, VehiclesCount INTEGER NOT NULL DEFAULT 1, MoveInDate TEXT NOT NULL DEFAULT '2026-01-01', TemporaryResidenceRegistered INTEGER NOT NULL DEFAULT 0, HasActiveContract INTEGER NOT NULL DEFAULT 0, IsDeleted INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE MeterReadings (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, RoomId INTEGER NOT NULL, Period TEXT NOT NULL, PreviousReading INTEGER NOT NULL DEFAULT 0, CurrentReading INTEGER NOT NULL DEFAULT 0, Status TEXT NOT NULL DEFAULT 'Đã lưu', WarningNote TEXT NOT NULL DEFAULT '', RecordedAt TEXT NOT NULL DEFAULT '2026-12-01');
                CREATE TABLE Invoices (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, RoomId INTEGER NOT NULL, TenantName TEXT NOT NULL DEFAULT '', Period TEXT NOT NULL, RoomRent TEXT NOT NULL DEFAULT '0', ElectricKwh INTEGER NOT NULL DEFAULT 0, ElectricAmount TEXT NOT NULL DEFAULT '0', OtherFees TEXT NOT NULL DEFAULT '0', PaidAmount TEXT NOT NULL DEFAULT '0', DueDate TEXT NOT NULL DEFAULT '2026-12-10', SentToTenant INTEGER NOT NULL DEFAULT 0, Status INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE Contracts (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, Code TEXT NOT NULL DEFAULT '', RoomName TEXT NOT NULL DEFAULT '', TenantName TEXT NOT NULL DEFAULT '', StartDate TEXT NOT NULL DEFAULT '2026-01-01', EndDate TEXT NOT NULL DEFAULT '2027-01-01', MonthlyRent TEXT NOT NULL DEFAULT '0', LandlordSigned INTEGER NOT NULL DEFAULT 1, TenantOtpSigned INTEGER NOT NULL DEFAULT 0, Status TEXT NOT NULL DEFAULT 'Hiệu lực');
                CREATE TABLE StaffMembers (Id INTEGER PRIMARY KEY AUTOINCREMENT, FullName TEXT NOT NULL, Phone TEXT NOT NULL, Role TEXT NOT NULL, AssignedProperties TEXT NOT NULL DEFAULT 'Tất cả', LastLogin TEXT NOT NULL DEFAULT '');
                INSERT INTO Properties (Name, Code) VALUES ('Nhà trọ Cũ Trước Mã Hóa', 'OLD');
                INSERT INTO Rooms (PropertyId, Name, Floor) VALUES (1, 'P999', 9);
            ";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        Assert.True(DatabaseSecurityService.IsPlaintextSqliteFile(dbPath));

        AppDbContext.CustomDbPathOverride = dbPath;
        DbSeeder.Initialize();

        // Sau Initialize -> file phải đã được mã hóa AES-256 và giữ nguyên dữ liệu cũ
        Assert.False(DatabaseSecurityService.IsPlaintextSqliteFile(dbPath));
        Assert.True(DatabaseSecurityService.IsEncryptedAndReadable(dbPath, out string encErr), encErr);

        using var db = new AppDbContext();
        Assert.Contains(db.Properties, p => p.Name == "Nhà trọ Cũ Trước Mã Hóa");
        Assert.Contains(db.Rooms, r => r.Name == "P999");
    }

    [Fact]
    public void BackupFile_IsEncrypted_AndRestoreSupportsLegacyPlaintextBackup()
    {
        string dbPath = Path.Combine(_tempRoot, "live.db");
        string backupDir = Path.Combine(_tempRoot, "backups");
        string safetyDir = Path.Combine(_tempRoot, "safety");
        AppDbContext.CustomDbPathOverride = dbPath;

        DbSeeder.Initialize();

        // 1. Kiểm tra bản backup xuất ra cũng được mã hóa AES-256
        Assert.True(AutoBackupService.RunBackupNow(out string encBackupPath, out string bkErr, targetFolderOverride: backupDir, label: "EncCheck"), bkErr);
        Assert.False(DatabaseSecurityService.IsPlaintextSqliteFile(encBackupPath));
        Assert.True(DatabaseSecurityService.IsEncryptedAndReadable(encBackupPath, out _));

        // 2. Tạo 1 file backup plaintext giả lập từ phiên bản cũ trước SQLCipher
        string legacyPlainBackup = Path.Combine(_tempRoot, "legacy_backup_v1_1.db");
        using (var plainConn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(legacyPlainBackup, pooling: false, encrypted: false)))
        {
            plainConn.Open();
            using var cmd = plainConn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE Properties (Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, Code TEXT NOT NULL DEFAULT 'NT', Address TEXT NOT NULL DEFAULT '', ElectricPricingMode TEXT NOT NULL DEFAULT 'Đơn giá cố định', ElectricUnitPrice TEXT NOT NULL DEFAULT '4000', WaterUnitPrice TEXT NOT NULL DEFAULT '100000', WifiFee TEXT NOT NULL DEFAULT '100000', TrashFee TEXT NOT NULL DEFAULT '30000', BankName TEXT NOT NULL DEFAULT '', BankAccountNumber TEXT NOT NULL DEFAULT '', BankAccountHolder TEXT NOT NULL DEFAULT '');
                CREATE TABLE Rooms (Id INTEGER PRIMARY KEY AUTOINCREMENT, PropertyId INTEGER NOT NULL, Name TEXT NOT NULL);
                INSERT INTO Properties (Name, Code) VALUES ('Dữ Liệu Từ Backup Cũ', 'LEG');
                INSERT INTO Rooms (PropertyId, Name) VALUES (1, '101');
            ";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        Assert.True(DatabaseSecurityService.IsPlaintextSqliteFile(legacyPlainBackup));

        // Khôi phục từ backup cũ -> phải thành công và tự động mã hóa lại DB sống
        bool ok = AutoBackupService.RestoreDatabase(legacyPlainBackup, out _, out string err, safetyBackupFolderOverride: safetyDir);
        Assert.True(ok, err);
        Assert.False(DatabaseSecurityService.IsPlaintextSqliteFile(dbPath));
        Assert.True(DatabaseSecurityService.IsEncryptedAndReadable(dbPath, out _));
    }

    [Fact]
    public void RestoreDatabase_RejectsFileEncryptedWithDifferentKey()
    {
        string dbPath = Path.Combine(_tempRoot, "live_main.db");
        string foreignDb = Path.Combine(_tempRoot, "foreign_key.db");
        AppDbContext.CustomDbPathOverride = dbPath;
        DbSeeder.Initialize();

        using (var foreignConn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(foreignDb, pooling: false, encrypted: true, keyOverride: "SOME_OTHER_APP_KEY_999")))
        {
            foreignConn.Open();
            using var cmd = foreignConn.CreateCommand();
            cmd.CommandText = "CREATE TABLE Properties (Id INTEGER PRIMARY KEY, Name TEXT); CREATE TABLE Rooms (Id INTEGER PRIMARY KEY, Name TEXT);";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        bool ok = AutoBackupService.RestoreDatabase(foreignDb, out _, out string err);
        Assert.False(ok);
        Assert.Contains("không hợp lệ", err, StringComparison.OrdinalIgnoreCase);
        Assert.True(DatabaseSecurityService.IsEncryptedAndReadable(dbPath, out _));
    }
}


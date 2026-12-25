using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using UniStayDesktop.Services;

namespace UniStayDesktop.Data;

public sealed record MigrationRunResult(
    int PreviousVersion,
    int CurrentVersion,
    int AppliedCount,
    bool IntegrityOk,
    string? BackupPath);

/// <summary>
/// Versioned, transactional, idempotent SQLite schema migrator with pre-migration backup
/// and post-migration PRAGMA integrity_check verification.
/// </summary>
public static class DatabaseMigrator
{
    public const int LatestSchemaVersion = 3;

    private sealed record SchemaMigrationStep(int Version, string Name, Action<SqliteConnection, SqliteTransaction> Apply);

    private static readonly IReadOnlyList<SchemaMigrationStep> Steps = new List<SchemaMigrationStep>
    {
        new(1, "20261222_BaselineLegacySchema", ApplyBaselineLegacySchema),
        new(2, "20261222_PerformanceIndexes", ApplyPerformanceIndexes),
        new(3, "20261222_InvoiceSnapshotsAndPayments", ApplyInvoiceSnapshotsAndPayments)
    };

    public static bool CheckEncryptedIntegrity(string dbPath, out string details, string? keyOverride = null)
        => DatabaseSecurityService.IsEncryptedAndReadable(dbPath, out details, keyOverride);

    public static bool CheckIntegrity(string dbPath, out string details)
    {
        details = string.Empty;
        if (!File.Exists(dbPath))
        {
            details = "Tệp cơ sở dữ liệu không tồn tại.";
            return false;
        }

        try
        {
            bool isPlaintext = DatabaseSecurityService.IsPlaintextSqliteFile(dbPath);
            using var conn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(
                dbPath,
                mode: SqliteOpenMode.ReadOnly,
                pooling: false,
                encrypted: !isPlaintext));
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check;";
            var result = cmd.ExecuteScalar()?.ToString()?.Trim() ?? string.Empty;
            details = result;
            return string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            details = ex.Message;
            return false;
        }
    }

    public static bool HasCoreTables(string dbPath)
    {
        if (!File.Exists(dbPath)) return false;
        try
        {
            bool isPlaintext = DatabaseSecurityService.IsPlaintextSqliteFile(dbPath);
            using var conn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(
                dbPath,
                mode: SqliteOpenMode.ReadOnly,
                pooling: false,
                encrypted: !isPlaintext));
            conn.Open();
            return TableExists(conn, "Properties") && TableExists(conn, "Rooms");
        }
        catch
        {
            return false;
        }
    }

    public static int GetSchemaVersion(string dbPath)
    {
        if (!File.Exists(dbPath)) return 0;
        try
        {
            bool isPlaintext = DatabaseSecurityService.IsPlaintextSqliteFile(dbPath);
            using var conn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(
                dbPath,
                mode: SqliteOpenMode.ReadOnly,
                pooling: false,
                encrypted: !isPlaintext));
            conn.Open();
            if (!TableExists(conn, "SchemaVersions")) return 0;
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COALESCE(MAX(Version), 0) FROM SchemaVersions;";
            var val = cmd.ExecuteScalar();
            return val is long l ? (int)l : Convert.ToInt32(val ?? 0);
        }
        catch
        {
            return 0;
        }
    }

    public static MigrationRunResult RunMigrations(string dbPath, Func<string?>? preMigrationBackup = null)
    {
        // Đảm bảo DB cũ chưa mã hóa được chuyển sang SQLCipher AES-256 trước khi chạy migration
        if (File.Exists(dbPath) && DatabaseSecurityService.IsPlaintextSqliteFile(dbPath))
        {
            DatabaseSecurityService.EnsureDatabaseEncrypted(dbPath);
        }

        using var conn = new SqliteConnection(DatabaseSecurityService.BuildConnectionString(
            dbPath,
            mode: SqliteOpenMode.ReadWriteCreate,
            pooling: false,
            encrypted: true));
        conn.Open();

        EnsureSchemaVersionsTable(conn);
        int currentVersion = ReadCurrentVersion(conn);

        if (currentVersion > LatestSchemaVersion)
        {
            // Không tự động hạ schema để tránh mất dữ liệu
            bool intact = CheckIntegrity(dbPath, out _);
            return new MigrationRunResult(currentVersion, currentVersion, 0, intact, null);
        }

        string? backupPath = null;
        int applied = 0;

        foreach (var step in Steps)
        {
            if (step.Version <= currentVersion) continue;

            if (applied == 0 && preMigrationBackup != null)
            {
                backupPath = preMigrationBackup();
            }

            using var tx = conn.BeginTransaction();
            try
            {
                step.Apply(conn, tx);
                RecordAppliedVersion(conn, tx, step.Version, step.Name);
                tx.Commit();
                currentVersion = step.Version;
                applied++;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        bool ok = CheckIntegrity(dbPath, out _);
        return new MigrationRunResult(currentVersion - applied, currentVersion, applied, ok, backupPath);
    }

    private static void EnsureSchemaVersionsTable(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"CREATE TABLE IF NOT EXISTS SchemaVersions (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Version INTEGER NOT NULL,
            Name TEXT NOT NULL,
            AppliedAt TEXT NOT NULL,
            AppVersion TEXT NOT NULL DEFAULT ''
        );";
        cmd.ExecuteNonQuery();
    }

    private static int ReadCurrentVersion(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(Version), 0) FROM SchemaVersions;";
        var val = cmd.ExecuteScalar();
        return val is long l ? (int)l : Convert.ToInt32(val ?? 0);
    }

    private static void RecordAppliedVersion(SqliteConnection conn, SqliteTransaction tx, int version, string name)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO SchemaVersions (Version, Name, AppliedAt, AppVersion) VALUES ($v, $n, $at, $app);";
        cmd.Parameters.AddWithValue("$v", version);
        cmd.Parameters.AddWithValue("$n", name);
        cmd.Parameters.AddWithValue("$at", DateTime.Now.ToString("O"));
        cmd.Parameters.AddWithValue("$app", AutoUpdateService.GetCurrentAppVersion());
        cmd.ExecuteNonQuery();
    }

    private static void ApplyBaselineLegacySchema(SqliteConnection conn, SqliteTransaction tx)
    {
        AddColumnIfMissing(conn, tx, "Properties", "ParkingFeePerVehicle", "TEXT NOT NULL DEFAULT '100000'");
        AddColumnIfMissing(conn, tx, "Properties", "WaterPricingMode", "TEXT NOT NULL DEFAULT 'Khoán theo người'");
        AddColumnIfMissing(conn, tx, "Properties", "WaterPricePerM3", "TEXT NOT NULL DEFAULT '18000'");
        AddColumnIfMissing(conn, tx, "Properties", "FirstHoursCount", "INTEGER NOT NULL DEFAULT 2");
        AddColumnIfMissing(conn, tx, "Properties", "FirstHoursPrice", "TEXT NOT NULL DEFAULT '80000'");
        AddColumnIfMissing(conn, tx, "Properties", "ExtraHourPrice", "TEXT NOT NULL DEFAULT '20000'");
        AddColumnIfMissing(conn, tx, "Properties", "OvernightPrice", "TEXT NOT NULL DEFAULT '180000'");
        AddColumnIfMissing(conn, tx, "Properties", "DailyPrice", "TEXT NOT NULL DEFAULT '250000'");
        AddColumnIfMissing(conn, tx, "Properties", "RoundingMinutes", "INTEGER NOT NULL DEFAULT 15");
        AddColumnIfMissing(conn, tx, "Properties", "OvernightCheckInHour", "INTEGER NOT NULL DEFAULT 21");
        AddColumnIfMissing(conn, tx, "Properties", "OvernightCheckOutHour", "INTEGER NOT NULL DEFAULT 12");
        AddColumnIfMissing(conn, tx, "Properties", "EarlyCheckInFeePerHour", "TEXT NOT NULL DEFAULT '20000'");
        AddColumnIfMissing(conn, tx, "Properties", "LateCheckOutFeePerHour", "TEXT NOT NULL DEFAULT '20000'");

        AddColumnIfMissing(conn, tx, "Tenants", "DateOfBirth", "TEXT NULL");
        AddColumnIfMissing(conn, tx, "Tenants", "Gender", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Tenants", "OldIdCardNumber", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Tenants", "IdCardIssueDate", "TEXT NULL");
        AddColumnIfMissing(conn, tx, "Tenants", "PermanentAddress", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Tenants", "LicensePlates", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Tenants", "EmergencyContact", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Tenants", "TempResidenceExpiry", "TEXT NULL");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS Roommates (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            TenantId INTEGER NOT NULL,
            FullName TEXT NOT NULL,
            Phone TEXT NOT NULL DEFAULT '',
            IdCardNumber TEXT NOT NULL DEFAULT '',
            Relationship TEXT NOT NULL DEFAULT 'Bạn cùng phòng'
        )");
        AddColumnIfMissing(conn, tx, "Roommates", "DateOfBirth", "TEXT NULL");
        AddColumnIfMissing(conn, tx, "Roommates", "Gender", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Roommates", "OldIdCardNumber", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Roommates", "IdCardIssueDate", "TEXT NULL");
        AddColumnIfMissing(conn, tx, "Roommates", "PermanentAddress", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Roommates", "TemporaryResidenceRegistered", "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(conn, tx, "Roommates", "TempResidenceExpiry", "TEXT NULL");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS SafetyChecks (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            Category TEXT NOT NULL DEFAULT 'PCCC',
            Title TEXT NOT NULL,
            Requirement TEXT NOT NULL DEFAULT '',
            IsCompliant INTEGER NOT NULL DEFAULT 0,
            NextDueDate TEXT NULL,
            Note TEXT NOT NULL DEFAULT '',
            UpdatedAt TEXT NOT NULL DEFAULT '2026-12-14'
        )");

        AddColumnIfMissing(conn, tx, "MeterReadings", "ImagePath", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "MeterReadings", "MeterType", "TEXT NOT NULL DEFAULT 'Electric'");
        AddColumnIfMissing(conn, tx, "Rooms", "Amenities", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Rooms", "Notes", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "Rooms", "Zone", "TEXT NOT NULL DEFAULT 'Khu A'");
        AddColumnIfMissing(conn, tx, "Invoices", "Note", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "StaffMembers", "Password", "TEXT NOT NULL DEFAULT ''");
        AddColumnIfMissing(conn, tx, "StaffMembers", "IsActive", "INTEGER NOT NULL DEFAULT 1");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS Expenses (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            Period TEXT NOT NULL DEFAULT '12/2026',
            Date TEXT NOT NULL,
            Category TEXT NOT NULL DEFAULT 'Điện EVN',
            Title TEXT NOT NULL,
            Amount TEXT NOT NULL DEFAULT '0',
            Note TEXT NOT NULL DEFAULT ''
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS MaintenanceTickets (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            RoomName TEXT NOT NULL,
            Title TEXT NOT NULL,
            Cost TEXT NOT NULL DEFAULT '0',
            PaidBy TEXT NOT NULL DEFAULT 'Chủ nhà',
            Status TEXT NOT NULL DEFAULT 'Đang xử lý',
            CreatedAt TEXT NOT NULL
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS RoomBookings (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            RoomName TEXT NOT NULL,
            CustomerName TEXT NOT NULL,
            Phone TEXT NOT NULL DEFAULT '',
            DepositAmount TEXT NOT NULL DEFAULT '1000000',
            ExpectedMoveIn TEXT NOT NULL,
            Status TEXT NOT NULL DEFAULT 'Đang giữ chỗ',
            Note TEXT NOT NULL DEFAULT ''
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS PriceHistories (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            ItemName TEXT NOT NULL,
            OldValue TEXT NOT NULL DEFAULT '',
            NewValue TEXT NOT NULL DEFAULT '',
            ChangedAt TEXT NOT NULL,
            Note TEXT NOT NULL DEFAULT ''
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS HourlyStays (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            RoomId INTEGER NOT NULL,
            GuestName TEXT NOT NULL DEFAULT '',
            IdCardNumber TEXT NOT NULL DEFAULT '',
            Phone TEXT NOT NULL DEFAULT '',
            StayType TEXT NOT NULL DEFAULT 'Theo giờ',
            CheckInTime TEXT NOT NULL,
            CheckOutTime TEXT NULL,
            RoomCharge TEXT NOT NULL DEFAULT '0',
            ServiceCharge TEXT NOT NULL DEFAULT '0',
            ServicesSummary TEXT NOT NULL DEFAULT '',
            PaidAmount TEXT NOT NULL DEFAULT '0',
            Status TEXT NOT NULL DEFAULT 'Đang ở',
            Note TEXT NOT NULL DEFAULT ''
        )");
        AddColumnIfMissing(conn, tx, "HourlyStays", "PaymentMethod", "TEXT NOT NULL DEFAULT 'Tiền mặt'");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS MinibarItems (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            Name TEXT NOT NULL,
            Unit TEXT NOT NULL DEFAULT 'Chai',
            UnitPrice TEXT NOT NULL DEFAULT '10000',
            StockQty INTEGER NOT NULL DEFAULT 24,
            MinStockAlert INTEGER NOT NULL DEFAULT 5,
            IsActive INTEGER NOT NULL DEFAULT 1
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS ShiftHandovers (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            ShiftName TEXT NOT NULL DEFAULT 'Ca ngày',
            HandoverStaff TEXT NOT NULL DEFAULT '',
            ReceiverStaff TEXT NOT NULL DEFAULT '',
            StartTime TEXT NOT NULL,
            EndTime TEXT NOT NULL,
            StaysCount INTEGER NOT NULL DEFAULT 0,
            OpeningCash TEXT NOT NULL DEFAULT '0',
            CashRevenue TEXT NOT NULL DEFAULT '0',
            TransferRevenue TEXT NOT NULL DEFAULT '0',
            CashExpenses TEXT NOT NULL DEFAULT '0',
            ActualClosingCash TEXT NOT NULL DEFAULT '0',
            Note TEXT NOT NULL DEFAULT ''
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS BlacklistedGuests (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            FullName TEXT NOT NULL,
            IdCardNumber TEXT NOT NULL DEFAULT '',
            Phone TEXT NOT NULL DEFAULT '',
            Reason TEXT NOT NULL DEFAULT '',
            Severity TEXT NOT NULL DEFAULT 'Cấm thuê',
            CreatedAt TEXT NOT NULL,
            CreatedBy TEXT NOT NULL DEFAULT ''
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS RoomAssets (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            RoomId INTEGER NOT NULL,
            AssetName TEXT NOT NULL,
            Quantity INTEGER NOT NULL DEFAULT 1,
            Condition TEXT NOT NULL DEFAULT 'Tốt',
            CompensationValue TEXT NOT NULL DEFAULT '0',
            Note TEXT NOT NULL DEFAULT '',
            UpdatedAt TEXT NOT NULL
        )");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS AuditLogs (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL DEFAULT 0,
            Timestamp TEXT NOT NULL,
            ActorName TEXT NOT NULL DEFAULT 'Hệ thống',
            ActorRole TEXT NOT NULL DEFAULT 'Quản lý',
            Action TEXT NOT NULL,
            Target TEXT NOT NULL DEFAULT '',
            Details TEXT NOT NULL DEFAULT ''
        )");
    }

    private static void ApplyPerformanceIndexes(SqliteConnection conn, SqliteTransaction tx)
    {
        CreateIndexIfTableExists(conn, tx, "Rooms", "IX_Rooms_PropertyId", "PropertyId");
        CreateIndexIfTableExists(conn, tx, "Tenants", "IX_Tenants_PropertyId_IsDeleted", "PropertyId, IsDeleted");
        CreateIndexIfTableExists(conn, tx, "Invoices", "IX_Invoices_PropertyId_Period", "PropertyId, Period");
        CreateIndexIfTableExists(conn, tx, "MeterReadings", "IX_MeterReadings_PropertyId_Period", "PropertyId, Period");
        CreateIndexIfTableExists(conn, tx, "HourlyStays", "IX_HourlyStays_PropertyId_Status", "PropertyId, Status");
        CreateIndexIfTableExists(conn, tx, "AuditLogs", "IX_AuditLogs_Timestamp", "Timestamp");
    }

    private static void ApplyInvoiceSnapshotsAndPayments(SqliteConnection conn, SqliteTransaction tx)
    {
        AddColumnIfMissing(conn, tx, "Invoices", "WaterAmount", "TEXT NOT NULL DEFAULT '0'");
        AddColumnIfMissing(conn, tx, "Invoices", "WifiAmount", "TEXT NOT NULL DEFAULT '0'");
        AddColumnIfMissing(conn, tx, "Invoices", "TrashAmount", "TEXT NOT NULL DEFAULT '0'");
        AddColumnIfMissing(conn, tx, "Invoices", "ParkingAmount", "TEXT NOT NULL DEFAULT '0'");

        Exec(conn, tx, @"CREATE TABLE IF NOT EXISTS Payments (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            PropertyId INTEGER NOT NULL,
            InvoiceId INTEGER NOT NULL,
            Amount TEXT NOT NULL DEFAULT '0',
            PaidAt TEXT NOT NULL,
            Method TEXT NOT NULL DEFAULT 'Tiền mặt',
            Note TEXT NOT NULL DEFAULT '',
            RecordedBy TEXT NOT NULL DEFAULT ''
        )");
        CreateIndexIfTableExists(conn, tx, "Payments", "IX_Payments_InvoiceId", "InvoiceId");
    }

    private static void CreateIndexIfTableExists(SqliteConnection conn, SqliteTransaction tx, string table, string indexName, string columns)
    {
        if (!TableExists(conn, table, tx)) return;
        Exec(conn, tx, $"CREATE INDEX IF NOT EXISTS {indexName} ON {table} ({columns});");
    }

    private static void AddColumnIfMissing(SqliteConnection conn, SqliteTransaction tx, string table, string column, string definition)
    {
        if (!TableExists(conn, table, tx)) return;
        if (ColumnExists(conn, table, column, tx)) return;
        Exec(conn, tx, $"ALTER TABLE {table} ADD COLUMN {column} {definition};");
    }

    private static bool TableExists(SqliteConnection conn, string tableName, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name=$name LIMIT 1;";
        cmd.Parameters.AddWithValue("$name", tableName);
        return cmd.ExecuteScalar() != null;
    }

    private static bool ColumnExists(SqliteConnection conn, string tableName, string columnName, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"PRAGMA table_info({tableName});";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void Exec(SqliteConnection conn, SqliteTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}

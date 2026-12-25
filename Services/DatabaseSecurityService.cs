using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace UniStayDesktop.Services;

/// <summary>
/// Quản lý mã hóa cơ sở dữ liệu bằng SQLCipher (AES-256-CBC + HMAC-SHA512).
/// - Tự động đăng ký provider native SQLCipher (SQLitePCLRaw.bundle_e_sqlcipher).
/// - Cung cấp connection string có khóa mã hóa chuẩn cho EF Core và Microsoft.Data.Sqlite.
/// - Tự động chuyển đổi an toàn các file SQLite cũ (chưa mã hóa) sang SQLCipher mà không mất dữ liệu.
/// </summary>
public static class DatabaseSecurityService
{
    private static readonly byte[] SqlitePlaintextHeader = Encoding.ASCII.GetBytes("SQLite format 3\0");
    private static readonly object InitLock = new();
    private static bool _providerInitialized;

    // Thành phần dẫn xuất khóa ứng dụng (PBKDF2-SHA256) — cho phép khôi phục file backup trên máy mới
    // trong khi vẫn chống mở trộm file .db trực tiếp bằng DB Browser / SQLiteStudio / công cụ ngoài.
    private const string AppKeySeed = "SoTro.UniStayDesktop::SQLCipher.AES256::v1::9F4C2B7E-6A18-4D53-91B0-3E8F2C4D7A19";
    private const string AppKeySalt = "SoTro.DB.Salt.2026.VN.Commercial";
    private static readonly string DerivedMasterKeyHex = DeriveMasterKeyHex();

    /// <summary>
    /// Cho phép bộ kiểm thử tự động ghi đè khóa mã hóa để test sai khóa / đổi khóa.
    /// </summary>
    public static string? CustomKeyOverride { get; set; }

    public static void InitializeProvider()
    {
        if (_providerInitialized) return;
        lock (InitLock)
        {
            if (_providerInitialized) return;
            SQLitePCL.Batteries_V2.Init();
            _providerInitialized = true;
        }
    }

    public static string GetEffectiveKey(string? keyOverride = null)
    {
        if (!string.IsNullOrEmpty(keyOverride))
            return keyOverride;
        if (!string.IsNullOrEmpty(CustomKeyOverride))
            return CustomKeyOverride!;
        return DerivedMasterKeyHex;
    }

    public static string BuildConnectionString(
        string dbPath,
        SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate,
        bool pooling = true,
        bool encrypted = true,
        string? keyOverride = null)
    {
        InitializeProvider();
        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = mode,
            Pooling = pooling
        };
        if (encrypted)
        {
            csb.Password = GetEffectiveKey(keyOverride);
        }
        return csb.ToString();
    }

    /// <summary>
    /// Trả về phiên bản SQLCipher đang chạy (VD: "4.6.1 community"), hoặc chuỗi rỗng nếu không dùng SQLCipher.
    /// </summary>
    public static string GetCipherVersion()
    {
        InitializeProvider();
        try
        {
            using var conn = new SqliteConnection("Data Source=:memory:");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA cipher_version;";
            return cmd.ExecuteScalar()?.ToString()?.Trim() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Kiểm tra 16 byte đầu của tệp có phải là header SQLite thuần ("SQLite format 3\0") hay không.
    /// Tệp đã mã hóa bằng SQLCipher sẽ không còn header này (toàn bộ trang 0 bị mã hóa AES-256).
    /// </summary>
    public static bool IsPlaintextSqliteFile(string dbPath)
    {
        if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath))
            return false;

        try
        {
            using var fs = new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length < SqlitePlaintextHeader.Length)
                return false;

            byte[] header = new byte[SqlitePlaintextHeader.Length];
            int read = fs.Read(header, 0, header.Length);
            if (read < SqlitePlaintextHeader.Length)
                return false;

            return header.SequenceEqual(SqlitePlaintextHeader);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Kiểm tra tệp tồn tại, không còn là SQLite thuần, và giải mã + vượt qua PRAGMA integrity_check bằng khóa hiện tại.
    /// </summary>
    public static bool IsEncryptedAndReadable(string dbPath, out string details, string? keyOverride = null)
    {
        details = string.Empty;
        if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath))
        {
            details = "Tệp cơ sở dữ liệu không tồn tại.";
            return false;
        }

        if (IsPlaintextSqliteFile(dbPath))
        {
            details = "Tệp đang ở dạng SQLite chưa mã hóa (plaintext).";
            return false;
        }

        try
        {
            using var conn = new SqliteConnection(BuildConnectionString(
                dbPath,
                mode: SqliteOpenMode.ReadOnly,
                pooling: false,
                encrypted: true,
                keyOverride: keyOverride));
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

    /// <summary>
    /// Nếu tệp CSDL đang tồn tại ở dạng SQLite thuần (chưa mã hóa từ phiên bản cũ),
    /// tự động xuất sang bản mã hóa SQLCipher AES-256, kiểm tra toàn vẹn rồi thay thế nguyên tử.
    /// Trả về true nếu vừa thực hiện chuyển đổi mã hóa, false nếu tệp chưa tồn tại hoặc đã mã hóa sẵn.
    /// </summary>
    public static bool EnsureDatabaseEncrypted(string dbPath)
    {
        InitializeProvider();
        if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath))
            return false;

        var info = new FileInfo(dbPath);
        if (info.Length == 0 || !IsPlaintextSqliteFile(dbPath))
            return false;

        string tempEncryptedPath = dbPath + $".encrypting.{Guid.NewGuid():N}.tmp";
        try
        {
            SqliteConnection.ClearAllPools();

            ExportEncryptedCopy(dbPath, tempEncryptedPath, sourceIsPlaintext: true);

            if (!IsEncryptedAndReadable(tempEncryptedPath, out string verifyErr))
            {
                throw new InvalidOperationException($"Xác minh tệp CSDL sau mã hóa SQLCipher thất bại: {verifyErr}");
            }

            SqliteConnection.ClearAllPools();
            TryDeleteFile(dbPath + "-wal");
            TryDeleteFile(dbPath + "-shm");
            File.Move(tempEncryptedPath, dbPath, overwrite: true);
            return true;
        }
        catch
        {
            TryDeleteFile(tempEncryptedPath);
            throw;
        }
    }

    /// <summary>
    /// Xuất toàn bộ dữ liệu & schema từ tệp CSDL nguồn (plaintext hoặc đã mã hóa) sang tệp đích mới
    /// được mã hóa bằng SQLCipher AES-256 (atomic, sạch WAL, không cần copy thô).
    /// </summary>
    public static void ExportEncryptedCopy(
        string sourceDbPath,
        string targetDbPath,
        bool? sourceIsPlaintext = null,
        string? keyOverride = null)
    {
        InitializeProvider();
        if (string.IsNullOrWhiteSpace(sourceDbPath) || !File.Exists(sourceDbPath))
            throw new FileNotFoundException("Không tìm thấy tệp cơ sở dữ liệu nguồn.", sourceDbPath);

        string? targetDir = Path.GetDirectoryName(targetDbPath);
        if (!string.IsNullOrEmpty(targetDir))
            Directory.CreateDirectory(targetDir);

        TryDeleteFile(targetDbPath);
        TryDeleteFile(targetDbPath + "-wal");
        TryDeleteFile(targetDbPath + "-shm");

        bool srcPlain = sourceIsPlaintext ?? IsPlaintextSqliteFile(sourceDbPath);
        string targetKey = GetEffectiveKey(keyOverride);

        using var srcConn = new SqliteConnection(BuildConnectionString(
            sourceDbPath,
            mode: SqliteOpenMode.ReadWriteCreate,
            pooling: false,
            encrypted: !srcPlain,
            keyOverride: keyOverride));
        srcConn.Open();

        string escapedTargetPath = EscapeSqlLiteral(Path.GetFullPath(targetDbPath));
        string escapedKey = EscapeSqlLiteral(targetKey);

        using (var cmd = srcConn.CreateCommand())
        {
            cmd.CommandText = $"ATTACH DATABASE '{escapedTargetPath}' AS encrypted_export KEY '{escapedKey}';";
            cmd.ExecuteNonQuery();
        }

        try
        {
            using (var exportCmd = srcConn.CreateCommand())
            {
                exportCmd.CommandText = "SELECT sqlcipher_export('encrypted_export');";
                exportCmd.ExecuteNonQuery();
            }
        }
        finally
        {
            try
            {
                using var detachCmd = srcConn.CreateCommand();
                detachCmd.CommandText = "DETACH DATABASE encrypted_export;";
                detachCmd.ExecuteNonQuery();
            }
            catch { }
        }
    }

    private static string DeriveMasterKeyHex()
    {
        byte[] keyBytes = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(AppKeySeed),
            Encoding.UTF8.GetBytes(AppKeySalt),
            iterations: 100_000,
            HashAlgorithmName.SHA256,
            outputLength: 32); // 256-bit AES key
        return Convert.ToHexString(keyBytes);
    }

    private static string EscapeSqlLiteral(string value)
        => value.Replace("'", "''");

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

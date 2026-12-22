using System;
using System.Security.Cryptography;
using System.Text;

namespace UniStayDesktop.Services;

/// <summary>
/// PBKDF2-SHA256 password hashing with per-password random salt, versioned format,
/// constant-time comparison, and transparent legacy plain-text verification for migration.
/// Format: PBKDF2$v1$&lt;iterations&gt;$&lt;base64-salt&gt;$&lt;base64-hash&gt;
/// </summary>
public static class PasswordHasher
{
    private const string Prefix = "PBKDF2$v1$";
    private const int SaltSize = 16;
    private const int KeySize = 32;
    public const int DefaultIterations = 120_000;
    public const int MinPasswordLength = 6;

    public static bool IsHashed(string? storedValue)
        => !string.IsNullOrEmpty(storedValue) && storedValue.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool ValidatePasswordStrength(string? password, out string error)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
        {
            error = $"Mật khẩu phải có ít nhất {MinPasswordLength} ký tự.";
            return false;
        }
        error = string.Empty;
        return true;
    }

    public static string HashPassword(string password, int iterations = DefaultIterations)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("Mật khẩu không được để trống.", nameof(password));
        if (iterations < 10_000)
            throw new ArgumentOutOfRangeException(nameof(iterations), "Số vòng lặp PBKDF2 quá thấp.");

        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            KeySize);

        return $"{Prefix}{iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string? password, string? storedHash)
        => VerifyPassword(password, storedHash, out _);

    public static bool VerifyPassword(string? password, string? storedHash, out bool needsRehash)
    {
        needsRehash = false;
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
            return false;

        if (!IsHashed(storedHash))
        {
            // Legacy plain-text comparison using constant-time equality
            byte[] providedBytes = Encoding.UTF8.GetBytes(password);
            byte[] storedBytes = Encoding.UTF8.GetBytes(storedHash);
            bool legacyMatch = providedBytes.Length == storedBytes.Length &&
                               CryptographicOperations.FixedTimeEquals(providedBytes, storedBytes);
            if (legacyMatch)
                needsRehash = true;
            return legacyMatch;
        }

        string[] parts = storedHash.Split('$');
        // Expected: ["PBKDF2", "v1", "<iterations>", "<salt>", "<hash>"]
        if (parts.Length != 5)
            return false;

        if (!int.TryParse(parts[2], out int iterations) || iterations < 10_000)
            return false;

        try
        {
            byte[] salt = Convert.FromBase64String(parts[3]);
            byte[] expectedHash = Convert.FromBase64String(parts[4]);

            byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expectedHash.Length);

            bool ok = CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
            if (ok && iterations < DefaultIterations)
                needsRehash = true;
            return ok;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}


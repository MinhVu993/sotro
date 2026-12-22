using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SoTroLicenseManager;

public sealed class IssuedLicenseRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    public string CustomerName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string HardwareId { get; set; } = string.Empty;
    public string PlanCode { get; set; } = "STPR";
    public string PlanName { get; set; } = string.Empty;
    public decimal AmountVnd { get; set; }
    public DateTime IssuedAt { get; set; } = DateTime.Now;
    public DateTime ExpiryDate { get; set; }
    public string LicenseKey { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;

    public string StatusLabel
    {
        get
        {
            if (ExpiryDate.Year >= 2099) return "Vĩnh viễn";
            int days = (int)(ExpiryDate.Date - DateTime.Today).TotalDays;
            if (days < 0) return "Đã hết hạn";
            if (days <= 30) return $"Sắp hết hạn ({days} ngày)";
            return $"Còn hạn ({days} ngày)";
        }
    }
}

public static class LicenseStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string LedgerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoTro",
        "LicenseManager",
        "licenses_issued.json");

    public static string FindDefaultPrivateKeyPath()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 7; i++)
        {
            string candidate = Path.Combine(dir, "installer", "private", "license-signing-key.json");
            if (File.Exists(candidate)) return candidate;
            var parent = Directory.GetParent(dir);
            if (parent == null) break;
            dir = parent.FullName;
        }
        return Path.Combine(Environment.CurrentDirectory, "installer", "private", "license-signing-key.json");
    }

    public static List<IssuedLicenseRecord> LoadLedger()
    {
        try
        {
            if (File.Exists(LedgerPath))
            {
                var json = File.ReadAllText(LedgerPath, Encoding.UTF8);
                return JsonSerializer.Deserialize<List<IssuedLicenseRecord>>(json, JsonOpts) ?? new();
            }
        }
        catch { }
        return new();
    }

    public static void SaveLedger(List<IssuedLicenseRecord> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LedgerPath)!);
        var json = JsonSerializer.Serialize(items, JsonOpts);
        File.WriteAllText(LedgerPath, json, new UTF8Encoding(false));
    }

    public static (string Key, string PlanCode, string PlanName, DateTime ExpiryDate) SignLicenseKey(
        string privateKeyJsonPath,
        string hardwareId,
        string planSelection)
    {
        if (!File.Exists(privateKeyJsonPath))
            throw new FileNotFoundException($"Không tìm thấy khóa riêng tư ECDSA tại: {privateKeyJsonPath}");

        using var doc = JsonDocument.Parse(File.ReadAllText(privateKeyJsonPath, Encoding.UTF8));
        var root = doc.RootElement;
        var ecParams = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint
            {
                X = Convert.FromBase64String(root.GetProperty("x").GetString()!),
                Y = Convert.FromBase64String(root.GetProperty("y").GetString()!)
            },
            D = Convert.FromBase64String(root.GetProperty("d").GetString()!)
        };

        var (code, planName, expiry) = planSelection switch
        {
            "6Months" => ("ST6M", "Gói Kinh doanh 6 Tháng", DateTime.Today.AddMonths(6)),
            "1Year" => ("ST1Y", "Gói Kinh doanh 1 Năm", DateTime.Today.AddYears(1)),
            _ => ("STPR", "Gói Thương mại Vĩnh viễn", new DateTime(2099, 12, 31))
        };

        string hw = string.IsNullOrWhiteSpace(hardwareId)
            ? "ALL-MACHINES"
            : hardwareId.Trim().ToUpperInvariant();
        string datePart = expiry.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        byte[] payloadBytes = Encoding.UTF8.GetBytes($"{code}|{datePart}|{hw}");

        using var ecdsa = ECDsa.Create(ecParams);
        byte[] sigBytes = ecdsa.SignData(payloadBytes, HashAlgorithmName.SHA256);

        string key = $"ST2.{ToBase64Url(payloadBytes)}.{ToBase64Url(sigBytes)}";
        return (key, code, planName, expiry);
    }

    public static string CsvCell(string? value)
    {
        string s = (value ?? string.Empty).Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ");
        if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t'))
            s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    private static string ToBase64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}


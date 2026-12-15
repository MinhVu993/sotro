using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace UniStayDesktop.Services;

public class LicenseState
{
    public string LicenseKey { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public DateTime FirstRunDate { get; set; } = DateTime.Today;
}

public record LicenseStatusInfo(
    bool IsValid,
    bool IsTrial,
    string PlanName,
    string ExpiryLabel,
    int DaysRemaining,
    string HardwareId,
    string CustomerName);

public static class LicenseService
{
    // Khóa bí mật HMAC dùng để ký mã bản quyền (khớp với installer/generate-license.ps1)
    private const string VendorSecret = "SoTro-Commercial-Edition-2026-SecretKey-v1";
    private const int TrialDays = 15;

    private static string StatePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoTro",
        "license.json");

    public static string GetHardwareId()
    {
        string raw = $"{Environment.MachineName}|{Environment.UserName}|{Environment.OSVersion.Platform}|{Environment.ProcessorCount}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        string hex = Convert.ToHexString(hash);
        return $"STHW-{hex[..4]}-{hex[4..8]}-{hex[8..12]}";
    }

    public static LicenseState LoadState()
    {
        try
        {
            if (File.Exists(StatePath))
            {
                var st = JsonSerializer.Deserialize<LicenseState>(File.ReadAllText(StatePath));
                if (st != null) return st;
            }
        }
        catch { }

        var initial = new LicenseState { FirstRunDate = DateTime.Today };
        SaveState(initial);
        return initial;
    }

    public static void SaveState(LicenseState state)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static LicenseStatusInfo GetCurrentStatus()
    {
        string hwId = GetHardwareId();
        var state = LoadState();

        if (!string.IsNullOrWhiteSpace(state.LicenseKey) &&
            TryVerifyKey(state.LicenseKey, hwId, out string planName, out DateTime expiryDate))
        {
            bool isLifetime = expiryDate.Year >= 2099;
            int daysLeft = isLifetime ? 99999 : (int)(expiryDate.Date - DateTime.Today).TotalDays;
            if (daysLeft >= 0)
            {
                string expText = isLifetime ? "Bản quyền vĩnh viễn" : $"Hiệu lực đến {expiryDate:dd/MM/yyyy} (còn {daysLeft} ngày)";
                return new LicenseStatusInfo(true, false, planName, expText, daysLeft, hwId, state.CustomerName);
            }
        }

        // Chế độ dùng thử 15 ngày
        int usedDays = Math.Max(0, (int)(DateTime.Today - state.FirstRunDate.Date).TotalDays);
        int remTrial = Math.Max(0, TrialDays - usedDays);
        DateTime trialEnd = state.FirstRunDate.Date.AddDays(TrialDays);
        return new LicenseStatusInfo(
            remTrial > 0,
            true,
            "Dùng thử Kinh doanh",
            remTrial > 0 ? $"Dùng thử đến {trialEnd:dd/MM/yyyy} (còn {remTrial} ngày)" : "Đã hết hạn dùng thử — Vui lòng kích hoạt",
            remTrial,
            hwId,
            state.CustomerName);
    }

    public static bool ActivateLicense(string key, string customerName, out string message)
    {
        string cleanKey = (key ?? "").Trim().ToUpperInvariant();
        string hwId = GetHardwareId();

        if (!TryVerifyKey(cleanKey, hwId, out string planName, out DateTime expiry))
        {
            message = "Mã bản quyền không hợp lệ hoặc không khớp với Mã máy (Hardware ID) này.";
            return false;
        }

        if (expiry.Date < DateTime.Today)
        {
            message = $"Mã bản quyền này đã hết hạn vào ngày {expiry:dd/MM/yyyy}.";
            return false;
        }

        var st = LoadState();
        st.LicenseKey = cleanKey;
        st.CustomerName = (customerName ?? "").Trim();
        SaveState(st);

        AuditService.Log("Kích hoạt bản quyền", planName, $"Kích hoạt thành công mã {cleanKey} cho máy {hwId}");
        message = expiry.Year >= 2099
            ? $"Kích hoạt thành công {planName} (Vĩnh viễn)!"
            : $"Kích hoạt thành công {planName} — hiệu lực đến {expiry:dd/MM/yyyy}!";
        return true;
    }

    public static string GenerateKeyForMachine(string hardwareId, string planCode, DateTime expiryDate)
    {
        // planCode: ST1Y (Gói 1 Năm) | STPR (Gói Vĩnh viễn Pro)
        string code = planCode.Trim().ToUpperInvariant();
        string hw = hardwareId.Trim().ToUpperInvariant();
        string datePart = expiryDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string sig = ComputeSignature(code, datePart, hw);
        return $"{code}-{datePart}-{sig[..4]}-{sig[4..8]}";
    }

    private static bool TryVerifyKey(string key, string currentHwId, out string planName, out DateTime expiryDate)
    {
        planName = string.Empty;
        expiryDate = DateTime.MinValue;

        // Định dạng: ST1Y-20271231-ABCD-EF12 hoặc STPR-20991231-ABCD-EF12
        var parts = key.Trim().ToUpperInvariant().Split('-');
        if (parts.Length != 4) return false;

        string code = parts[0];
        string datePart = parts[1];
        string providedSig = parts[2] + parts[3];

        if (code != "ST1Y" && code != "STPR" && code != "ST6M")
            return false;

        if (!DateTime.TryParseExact(datePart, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out expiryDate))
            return false;

        // Hỗ trợ cả key khóa theo máy (Hardware ID) và key Master đa máy (ALL-MACHINES)
        string expectedHwSig = ComputeSignature(code, datePart, currentHwId.ToUpperInvariant());
        string expectedMasterSig = ComputeSignature(code, datePart, "ALL-MACHINES");

        if (!string.Equals(providedSig, expectedHwSig, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(providedSig, expectedMasterSig, StringComparison.OrdinalIgnoreCase))
            return false;

        planName = code switch
        {
            "STPR" => "Gói Thương mại Vĩnh viễn",
            "ST1Y" => "Gói Kinh doanh 1 Năm",
            "ST6M" => "Gói Kinh doanh 6 Tháng",
            _ => "Gói Bản quyền"
        };
        return true;
    }

    private static string ComputeSignature(string code, string datePart, string hwId)
    {
        string payload = $"{code}|{datePart}|{hwId}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(VendorSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash)[..8];
    }
}


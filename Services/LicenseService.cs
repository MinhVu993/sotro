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
    public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;
}

public record LicenseStatusInfo(
    bool IsValid,
    bool IsTrial,
    string PlanName,
    string ExpiryLabel,
    int DaysRemaining,
    string HardwareId,
    string CustomerName,
    bool ClockRollbackDetected = false);

/// <summary>
/// Asymmetric ECDSA P-256 license verification service.
/// Only the Public Key is embedded in the client application;
/// the Private Key lives exclusively in the offline vendor signing tool (installer/generate-license.ps1).
/// Key format: ST2.&lt;Base64Url(PLAN|YYYYMMDD|HWID)&gt;.&lt;Base64Url(ECDSA_P256_SHA256_SIG)&gt;
/// </summary>
public static class LicenseService
{
    private const int TrialDays = 15;
    private const string KeyVersionPrefix = "ST2";

    // ECDSA P-256 Public Key ONLY (khớp với khóa riêng tư trong installer/private/license-signing-key.json)
    private const string PublicKeyXBase64 = "crpGH/JK9o9oASYSRmOkriykakmNAcG1v8kDG+NCHlg=";
    private const string PublicKeyYBase64 = "keoQRtoDaAmX/S9XuZl5bziSZ3tsMAhX3ilOPBzdmnc=";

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
                if (st != null)
                {
                    if (st.LastSeenUtc == default)
                        st.LastSeenUtc = DateTime.UtcNow;
                    return st;
                }
            }
        }
        catch { }

        var initial = new LicenseState
        {
            FirstRunDate = DateTime.Today,
            LastSeenUtc = DateTime.UtcNow
        };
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

    public static LicenseStatusInfo GetCurrentStatus(DateTime? nowUtcOverride = null)
    {
        string hwId = GetHardwareId();
        var state = LoadState();
        DateTime nowUtc = nowUtcOverride ?? DateTime.UtcNow;

        bool clockRollback = nowUtc < state.LastSeenUtc.AddHours(-24);
        DateTime effectiveDate = clockRollback
            ? state.LastSeenUtc.ToLocalTime().Date
            : nowUtc.ToLocalTime().Date;

        if (!clockRollback && nowUtc > state.LastSeenUtc)
        {
            state.LastSeenUtc = nowUtc;
            SaveState(state);
        }

        if (!string.IsNullOrWhiteSpace(state.LicenseKey) &&
            TryVerifyKey(state.LicenseKey, hwId, out string planName, out DateTime expiryDate))
        {
            bool isLifetime = expiryDate.Year >= 2099;
            int daysLeft = isLifetime ? 99999 : (int)(expiryDate.Date - effectiveDate).TotalDays;
            if (daysLeft >= 0)
            {
                string expText = isLifetime
                    ? "Bản quyền vĩnh viễn"
                    : $"Hiệu lực đến {expiryDate:dd/MM/yyyy} (còn {daysLeft} ngày)";
                return new LicenseStatusInfo(true, false, planName, expText, daysLeft, hwId, state.CustomerName, clockRollback);
            }
        }

        // Chế độ dùng thử 15 ngày
        int usedDays = Math.Max(0, (int)(effectiveDate - state.FirstRunDate.Date).TotalDays);
        int remTrial = Math.Max(0, TrialDays - usedDays);
        DateTime trialEnd = state.FirstRunDate.Date.AddDays(TrialDays);
        return new LicenseStatusInfo(
            remTrial > 0,
            true,
            "Dùng thử Kinh doanh",
            remTrial > 0
                ? $"Dùng thử đến {trialEnd:dd/MM/yyyy} (còn {remTrial} ngày)"
                : "Đã hết hạn dùng thử — Vui lòng kích hoạt bản quyền",
            remTrial,
            hwId,
            state.CustomerName,
            clockRollback);
    }

    public static bool ActivateLicense(string key, string customerName, out string message)
    {
        string cleanKey = (key ?? "").Trim();
        string hwId = GetHardwareId();

        if (!TryVerifyKey(cleanKey, hwId, out string planName, out DateTime expiry))
        {
            AuditService.Log("Kích hoạt bản quyền thất bại", hwId, $"Mã không hợp lệ ({AuditService.MaskLicenseKey(cleanKey)})");
            message = "Mã bản quyền không hợp lệ, đã bị chỉnh sửa hoặc không khớp với Mã máy (Hardware ID) này.";
            return false;
        }

        if (expiry.Date < DateTime.Today)
        {
            AuditService.Log("Kích hoạt bản quyền thất bại", hwId, $"Mã đã hết hạn ({expiry:dd/MM/yyyy})");
            message = $"Mã bản quyền này đã hết hạn vào ngày {expiry:dd/MM/yyyy}.";
            return false;
        }

        var st = LoadState();
        st.LicenseKey = cleanKey;
        st.CustomerName = (customerName ?? "").Trim();
        st.LastSeenUtc = DateTime.UtcNow;
        SaveState(st);

        AuditService.Log("Kích hoạt bản quyền", planName, $"Kích hoạt thành công ({AuditService.MaskLicenseKey(cleanKey)}) cho máy {hwId}");
        message = expiry.Year >= 2099
            ? $"Kích hoạt thành công {planName} (Vĩnh viễn)!"
            : $"Kích hoạt thành công {planName} — hiệu lực đến {expiry:dd/MM/yyyy}!";
        return true;
    }

    public static bool TryVerifyKey(string key, string currentHwId, out string planName, out DateTime expiryDate)
    {
        byte[] pubX = Convert.FromBase64String(PublicKeyXBase64);
        byte[] pubY = Convert.FromBase64String(PublicKeyYBase64);
        return TryVerifyKeyWithPublicKey(key, currentHwId, pubX, pubY, out planName, out expiryDate);
    }

    public static bool TryVerifyKeyWithPublicKey(
        string key,
        string currentHwId,
        byte[] publicKeyX,
        byte[] publicKeyY,
        out string planName,
        out DateTime expiryDate)
    {
        planName = string.Empty;
        expiryDate = DateTime.MinValue;

        if (string.IsNullOrWhiteSpace(key))
            return false;

        // Định dạng: ST2.<Base64Url(payload)>.<Base64Url(signature)>
        var segments = key.Trim().Split('.');
        if (segments.Length != 3 || !string.Equals(segments[0], KeyVersionPrefix, StringComparison.Ordinal))
            return false;

        byte[] payloadBytes;
        byte[] sigBytes;
        try
        {
            payloadBytes = FromBase64Url(segments[1]);
            sigBytes = FromBase64Url(segments[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        // Xác minh chữ ký số ECDSA P-256 (SHA-256)
        try
        {
            using var ecdsa = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = publicKeyX, Y = publicKeyY }
            });

            if (!ecdsa.VerifyData(payloadBytes, sigBytes, HashAlgorithmName.SHA256))
                return false;
        }
        catch
        {
            return false;
        }

        // Payload đã xác thực: "{PLAN}|{YYYYMMDD}|{HWID}"
        string payload = Encoding.UTF8.GetString(payloadBytes);
        var parts = payload.Split('|');
        if (parts.Length != 3)
            return false;

        string code = parts[0].Trim().ToUpperInvariant();
        string datePart = parts[1].Trim();
        string keyHwId = parts[2].Trim().ToUpperInvariant();

        if (code != "ST1Y" && code != "STPR" && code != "ST6M")
            return false;

        if (!DateTime.TryParseExact(datePart, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out expiryDate))
            return false;

        string normalizedCurrentHw = (currentHwId ?? string.Empty).Trim().ToUpperInvariant();
        if (!string.Equals(keyHwId, normalizedCurrentHw, StringComparison.Ordinal) &&
            !string.Equals(keyHwId, "ALL-MACHINES", StringComparison.Ordinal))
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

    public static string ToBase64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] FromBase64Url(string input)
    {
        string padded = input.Replace('-', '+').Replace('_', '/');
        int mod = padded.Length % 4;
        if (mod == 2) padded += "==";
        else if (mod == 3) padded += "=";
        else if (mod == 1) throw new FormatException("Invalid Base64Url length.");
        return Convert.FromBase64String(padded);
    }
}

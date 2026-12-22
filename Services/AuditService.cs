using System;
using System.Linq;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Services;

public static class AuditService
{
    public static string CurrentUser { get; set; } = "Hệ thống";
    public static string CurrentRole { get; set; } = "Hệ thống";

    public static void SetSession(string user, string role)
    {
        CurrentUser = string.IsNullOrWhiteSpace(user) ? "Hệ thống" : user.Trim();
        CurrentRole = string.IsNullOrWhiteSpace(role) ? "Hệ thống" : role.Trim();
    }

    public static void Log(string action, string target, string details, int propertyId = 0)
    {
        try
        {
            using var db = new AppDbContext();
            db.AuditLogs.Add(new AuditLog
            {
                PropertyId = propertyId,
                Timestamp = DateTime.Now,
                ActorName = CurrentUser,
                ActorRole = CurrentRole,
                Action = action,
                Target = target,
                Details = details
            });
            db.SaveChanges();
        }
        catch
        {
            // Không chặn luồng nghiệp vụ nếu ghi log gặp sự cố
        }
    }

    /// <summary>
    /// Che số điện thoại khi ghi vào AuditLog (VD: 0901234567 -> 090****567).
    /// </summary>
    public static string MaskPhone(string? phone)
    {
        string s = (phone ?? string.Empty).Trim();
        if (s.Length <= 4) return "****";
        if (s.Length <= 6) return s[..2] + new string('*', s.Length - 2);
        return s[..3] + new string('*', s.Length - 6) + s[^3..];
    }

    /// <summary>
    /// Che số CCCD/CMND khi ghi vào AuditLog (VD: 079200012345 -> 079******345).
    /// </summary>
    public static string MaskIdCard(string? idCard)
    {
        string s = (idCard ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(s)) return string.Empty;
        if (s.Length <= 4) return "****";
        if (s.Length <= 6) return s[..2] + new string('*', s.Length - 2);
        return s[..3] + new string('*', s.Length - 6) + s[^3..];
    }

    /// <summary>
    /// Che mã bản quyền khi ghi vào AuditLog để không lộ khóa/chữ ký đầy đủ.
    /// </summary>
    public static string MaskLicenseKey(string? key)
    {
        string s = (key ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(s)) return "****";
        if (s.Length <= 12) return s[..Math.Min(4, s.Length)] + "-****";
        return $"{s[..8]}...{s[^4..]}";
    }

    /// <summary>
    /// Bảo vệ xuất CSV theo chuẩn RFC 4180 và chống CSV Formula Injection (=, +, -, @, Tab, CR).
    /// </summary>
    public static string CsvCell(string? value)
    {
        string s = (value ?? string.Empty).Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ");
        if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t'))
            s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    public static BlacklistedGuest? CheckBlacklist(string? idCard, string? phone)
    {
        string cleanId = (idCard ?? "").Trim();
        string cleanPhone = (phone ?? "").Trim();
        if (string.IsNullOrEmpty(cleanId) && string.IsNullOrEmpty(cleanPhone))
            return null;

        try
        {
            using var db = new AppDbContext();
            return db.BlacklistedGuests
                .OrderByDescending(b => b.CreatedAt)
                .FirstOrDefault(b =>
                    (!string.IsNullOrEmpty(cleanId) && b.IdCardNumber == cleanId) ||
                    (!string.IsNullOrEmpty(cleanPhone) && cleanPhone.Length >= 8 && b.Phone == cleanPhone));
        }
        catch
        {
            return null;
        }
    }
}

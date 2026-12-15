using System;
using System.Linq;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Services;

public static class AuditService
{
    public static string CurrentUser { get; set; } = "Chủ nhà";
    public static string CurrentRole { get; set; } = "Quản lý";

    public static void SetSession(string user, string role)
    {
        CurrentUser = string.IsNullOrWhiteSpace(user) ? "Chủ nhà" : user.Trim();
        CurrentRole = string.IsNullOrWhiteSpace(role) ? "Quản lý" : role.Trim();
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


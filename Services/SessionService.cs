using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using UniStayDesktop.Models;

namespace UniStayDesktop.Services;

public enum AppPermission
{
    ViewDashboard,
    ManageRooms,
    ManageHourlyStays,
    ManageOperations,
    ManageTenants,
    ManageContracts,
    ManageCompliance,
    ManageMeters,
    ManageInvoices,
    ManageExpenses,
    ViewRevenue,
    ManageProperties,
    ManageStaff,
    ManageSettings,
    BackupRestore
}

/// <summary>
/// Manages authenticated user session, brute-force lockout protection,
/// service-level role authorization, and multi-property scope filtering.
/// </summary>
public static class SessionService
{
    private sealed class LoginAttemptState
    {
        public int FailedCount;
        public DateTime LockoutUntilUtc = DateTime.MinValue;
    }

    public const int MaxFailedAttempts = 5;
    private static readonly ConcurrentDictionary<string, LoginAttemptState> _loginAttempts = new(StringComparer.OrdinalIgnoreCase);

    public static int CurrentStaffId { get; private set; }
    public static string CurrentUserName { get; private set; } = string.Empty;
    public static string CurrentPhone { get; private set; } = string.Empty;
    public static string CurrentRole { get; private set; } = string.Empty;
    public static string AssignedPropertiesRaw { get; private set; } = "Tất cả cơ sở";
    public static bool IsAuthenticated { get; private set; }

    public static void StartSession(StaffMember staff)
    {
        CurrentStaffId = staff.Id;
        CurrentUserName = string.IsNullOrWhiteSpace(staff.FullName) ? staff.Phone : staff.FullName.Trim();
        CurrentPhone = (staff.Phone ?? string.Empty).Trim();
        CurrentRole = NormalizeRole(staff.Role);
        AssignedPropertiesRaw = string.IsNullOrWhiteSpace(staff.AssignedProperties)
            ? "Tất cả cơ sở"
            : staff.AssignedProperties.Trim();
        IsAuthenticated = true;

        ResetLoginFailures(CurrentPhone);
        AuditService.SetSession(CurrentUserName, CurrentRole);
        AuditService.Log("Đăng nhập hệ thống", CurrentUserName, $"Đăng nhập với vai trò {CurrentRole}");
    }

    public static void EndSession()
    {
        if (IsAuthenticated)
        {
            AuditService.Log("Đăng xuất hệ thống", CurrentUserName, $"Kết thúc phiên làm việc ({CurrentRole})");
        }

        CurrentStaffId = 0;
        CurrentUserName = string.Empty;
        CurrentPhone = string.Empty;
        CurrentRole = string.Empty;
        AssignedPropertiesRaw = "Tất cả cơ sở";
        IsAuthenticated = false;
        AuditService.SetSession("Hệ thống", "Hệ thống");
    }

    public static string NormalizeRole(string? role)
    {
        string r = (role ?? string.Empty).Trim();
        return r switch
        {
            "Chủ nhà" => "Chủ nhà",
            "Quản lý" => "Quản lý",
            "Kế toán" => "Kế toán",
            "Vận hành" => "Vận hành",
            _ => "Vận hành"
        };
    }

    public static bool CheckLoginAllowed(string phone, out TimeSpan remainingLockout, DateTime? nowUtc = null)
    {
        remainingLockout = TimeSpan.Zero;
        string key = NormalizePhoneKey(phone);
        if (!_loginAttempts.TryGetValue(key, out var state))
            return true;

        DateTime now = nowUtc ?? DateTime.UtcNow;
        if (state.LockoutUntilUtc > now)
        {
            remainingLockout = state.LockoutUntilUtc - now;
            return false;
        }
        return true;
    }

    public static (int FailedCount, TimeSpan LockoutDuration) RecordFailedLogin(string phone, DateTime? nowUtc = null)
    {
        string key = NormalizePhoneKey(phone);
        DateTime now = nowUtc ?? DateTime.UtcNow;
        var state = _loginAttempts.GetOrAdd(key, _ => new LoginAttemptState());

        lock (state)
        {
            if (state.LockoutUntilUtc != DateTime.MinValue && state.LockoutUntilUtc <= now)
            {
                // Previous lockout expired; continue counting to escalate if still failing
                state.LockoutUntilUtc = DateTime.MinValue;
            }

            state.FailedCount++;
            TimeSpan lockout = TimeSpan.Zero;
            if (state.FailedCount >= MaxFailedAttempts)
            {
                int tier = Math.Min(3, (state.FailedCount - MaxFailedAttempts) / MaxFailedAttempts + 1);
                lockout = tier switch
                {
                    1 => TimeSpan.FromSeconds(60),
                    2 => TimeSpan.FromMinutes(3),
                    _ => TimeSpan.FromMinutes(5)
                };
                state.LockoutUntilUtc = now.Add(lockout);
            }

            return (state.FailedCount, lockout);
        }
    }

    public static void ResetLoginFailures(string phone)
    {
        _loginAttempts.TryRemove(NormalizePhoneKey(phone), out _);
    }

    public static void ClearAllLoginFailures() => _loginAttempts.Clear();

    public static bool CanAccessPage(string page)
    {
        if (!IsAuthenticated) return false;
        return page switch
        {
            "Dashboard" => HasPermission(AppPermission.ViewDashboard),
            "Rooms" => HasPermission(AppPermission.ManageRooms),
            "Hourly" => HasPermission(AppPermission.ManageHourlyStays),
            "Operations" => HasPermission(AppPermission.ManageOperations),
            "Tenants" => HasPermission(AppPermission.ManageTenants),
            "Contracts" => HasPermission(AppPermission.ManageContracts),
            "Compliance" => HasPermission(AppPermission.ManageCompliance),
            "Meters" => HasPermission(AppPermission.ManageMeters),
            "Invoices" => HasPermission(AppPermission.ManageInvoices),
            "Expenses" => HasPermission(AppPermission.ManageExpenses),
            "Revenue" => HasPermission(AppPermission.ViewRevenue),
            "Properties" => HasPermission(AppPermission.ManageProperties),
            "Staff" => HasPermission(AppPermission.ManageStaff),
            "Settings" => HasPermission(AppPermission.ManageSettings),
            _ => false
        };
    }

    public static bool HasPermission(AppPermission permission)
        => HasPermission(CurrentRole, permission);

    public static bool HasPermission(string role, AppPermission permission)
    {
        string normalized = NormalizeRole(role);
        if (normalized is "Chủ nhà" or "Quản lý")
            return true;

        if (normalized == "Kế toán")
        {
            return permission is
                AppPermission.ViewDashboard or
                AppPermission.ManageHourlyStays or
                AppPermission.ManageMeters or
                AppPermission.ManageInvoices or
                AppPermission.ManageExpenses or
                AppPermission.ViewRevenue;
        }

        // Vận hành
        return permission is
            AppPermission.ViewDashboard or
            AppPermission.ManageRooms or
            AppPermission.ManageHourlyStays or
            AppPermission.ManageOperations or
            AppPermission.ManageTenants or
            AppPermission.ManageMeters or
            AppPermission.ManageCompliance;
    }

    public static List<Property> FilterAllowedProperties(IEnumerable<Property> allProperties)
        => FilterAllowedProperties(allProperties, CurrentRole, AssignedPropertiesRaw);

    public static List<Property> FilterAllowedProperties(IEnumerable<Property> allProperties, string role, string? assignedPropertiesRaw)
    {
        var list = allProperties.ToList();
        string normalizedRole = NormalizeRole(role);
        string assigned = (assignedPropertiesRaw ?? string.Empty).Trim();

        if (normalizedRole == "Chủ nhà" ||
            string.IsNullOrEmpty(assigned) ||
            assigned.Equals("Tất cả cơ sở", StringComparison.OrdinalIgnoreCase))
        {
            return list;
        }

        var tokens = assigned
            .Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return list.Where(p =>
            tokens.Contains(p.Name) ||
            (!string.IsNullOrWhiteSpace(p.Code) && tokens.Contains(p.Code)) ||
            tokens.Contains(p.Id.ToString())).ToList();
    }

    public static bool CanAccessProperty(Property property)
        => FilterAllowedProperties(new[] { property }).Count > 0;

    /// <summary>
    /// Enforces role + property scope guard inside View/Service actions.
    /// Returns true if no authenticated UI session is active (e.g. headless unit tests)
    /// or if the current session holds the permission and property scope.
    /// </summary>
    public static bool EnsureActionAllowed(AppPermission permission, int propertyId = 0, IEnumerable<Property>? knownProperties = null)
    {
        if (!IsAuthenticated) return true;
        if (!HasPermission(permission))
        {
            AuditService.Log("Từ chối thao tác", permission.ToString(), $"Vai trò {CurrentRole} không có quyền {permission}", propertyId);
            return false;
        }
        if (propertyId > 0 && knownProperties != null)
        {
            var prop = knownProperties.FirstOrDefault(p => p.Id == propertyId);
            if (prop != null && !CanAccessProperty(prop))
            {
                AuditService.Log("Từ chối truy cập cơ sở", prop.Name, $"Tài khoản {CurrentUserName} không được phân quyền cơ sở này", propertyId);
                return false;
            }
        }
        return true;
    }

    private static string NormalizePhoneKey(string? phone)
    {
        string cleaned = (phone ?? string.Empty).Trim();
        return string.IsNullOrEmpty(cleaned) ? "__empty__" : cleaned;
    }
}


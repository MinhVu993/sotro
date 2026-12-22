using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class StaffView : UserControl
{
    public StaffView()
    {
        InitializeComponent();
        LoadStaff();
        LoadAuditLogs();
    }

    private void ShowStaffTab_Click(object? sender, RoutedEventArgs e) => SwitchTab(false);
    private void ShowAuditTab_Click(object? sender, RoutedEventArgs e)
    {
        LoadAuditLogs();
        SwitchTab(true);
    }

    private void SwitchTab(bool auditMode)
    {
        TabStaffBtn.Classes.Set("active", !auditMode);
        TabAuditBtn.Classes.Set("active", auditMode);
        RoleCardsPanel.IsVisible = !auditMode;
        StaffPanel.IsVisible = !auditMode;
        AddStaffBtn.IsVisible = !auditMode;

        AuditPanel.IsVisible = auditMode;
        AuditSearchBox.IsVisible = auditMode;
        ExportAuditBtn.IsVisible = auditMode;
    }

    private void LoadStaff()
    {
        using var db = new AppDbContext();
        var list = db.StaffMembers.OrderBy(s => s.Id).ToList();
        StaffGrid.ItemsSource = list.Select((s, idx) => new
        {
            Index = idx + 1,
            s.Id,
            s.FullName,
            s.Phone,
            s.Role,
            s.AssignedProperties,
            StatusText = s.IsActive ? "Hoạt động" : "Đã khoá",
            ToggleLockText = s.IsActive ? "Khoá" : "Mở",
            LastLoginStr = s.LastLogin.ToString("dd/MM/yyyy HH:mm")
        }).ToList();
    }

    private void AuditSearch_Changed(object? sender, TextChangedEventArgs e) => LoadAuditLogs();

    private void LoadAuditLogs()
    {
        string kw = (AuditSearchBox.Text ?? "").Trim();
        using var db = new AppDbContext();
        var query = db.AuditLogs.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id).AsQueryable();
        var list = query.Take(500).ToList();

        if (!string.IsNullOrEmpty(kw))
        {
            list = list.Where(a =>
                a.ActorName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                a.Action.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                a.Target.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                a.Details.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        AuditGrid.ItemsSource = list.Select((a, idx) => new
        {
            Index = idx + 1,
            TimeStr = a.Timestamp.ToString("dd/MM/yyyy HH:mm:ss"),
            a.ActorName,
            a.ActorRole,
            a.Action,
            Target = string.IsNullOrEmpty(a.Target) ? "—" : a.Target,
            Details = string.IsNullOrEmpty(a.Details) ? "—" : a.Details
        }).ToList();
    }

    private void ExportAudit_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.ManageStaff)) return;
        using var db = new AppDbContext();
        var list = db.AuditLogs.OrderByDescending(a => a.Timestamp).Take(1000).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("STT,ThoiGian,NguoiThucHien,VaiTro,HanhDong,DoiTuong,ChiTiet");
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            sb.AppendLine(string.Join(",",
                (i + 1).ToString(),
                AuditService.CsvCell(a.Timestamp.ToString("dd/MM/yyyy HH:mm:ss")),
                AuditService.CsvCell(a.ActorName),
                AuditService.CsvCell(a.ActorRole),
                AuditService.CsvCell(a.Action),
                AuditService.CsvCell(a.Target),
                AuditService.CsvCell(a.Details)));
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"SoTro_AuditLog_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        AuditService.Log("Xuất nhật ký AuditLog", Path.GetFileName(path), $"Xuất {list.Count} dòng nhật ký");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private async void AddStaff_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.ManageStaff)) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var propNames = db.Properties.Select(p => p.Name).ToList();

        var dlg = new AddStaffDialog(propNames);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        db.StaffMembers.Add(new StaffMember
        {
            FullName = dlg.FullName,
            Phone = dlg.Phone,
            Password = PasswordHasher.HashPassword(dlg.Password),
            Role = dlg.Role,
            AssignedProperties = dlg.AssignedProperties,
            IsActive = dlg.IsStaffActive,
            LastLogin = DateTime.Now
        });
        db.SaveChanges();
        AuditService.Log("Thêm tài khoản nhân viên", dlg.FullName, $"SĐT: {AuditService.MaskPhone(dlg.Phone)} · Vai trò: {dlg.Role} · Cơ sở: {dlg.AssignedProperties}");
        LoadStaff();
    }

    private async void EditStaff_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.ManageStaff)) return;
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var staff = db.StaffMembers.Find(id);
        if (staff == null) return;
        var propNames = db.Properties.Select(p => p.Name).ToList();

        var dlg = new AddStaffDialog(propNames, staff);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        staff.FullName = dlg.FullName;
        staff.Phone = dlg.Phone;
        bool passwordChanged = false;
        if (!string.IsNullOrEmpty(dlg.Password))
        {
            staff.Password = PasswordHasher.HashPassword(dlg.Password);
            passwordChanged = true;
        }
        staff.Role = dlg.Role;
        staff.AssignedProperties = dlg.AssignedProperties;
        staff.IsActive = dlg.IsStaffActive;
        db.SaveChanges();
        string extra = passwordChanged ? " · Đã đổi mật khẩu" : string.Empty;
        AuditService.Log("Sửa tài khoản nhân viên", staff.FullName, $"Vai trò: {staff.Role} · Cơ sở: {staff.AssignedProperties}{extra}");
        LoadStaff();
    }

    private void ToggleLock_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.ManageStaff)) return;
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var ownerAccount = db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
        var staff = db.StaffMembers.Find(id);
        if (staff == null || (ownerAccount != null && staff.Id == ownerAccount.Id)) return;
        staff.IsActive = !staff.IsActive;
        db.SaveChanges();
        AuditService.Log(staff.IsActive ? "Mở khoá nhân viên" : "Khoá tài khoản nhân viên", staff.FullName, $"SĐT: {AuditService.MaskPhone(staff.Phone)}");
        LoadStaff();
    }

    private async void DeleteStaff_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.ManageStaff)) return;
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var ownerAccount = db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
        var staff = db.StaffMembers.Find(id);
        if (staff == null || (ownerAccount != null && staff.Id == ownerAccount.Id)) return;

        var confirm = new ConfirmDialog("Xoá nhân viên", $"Bạn có chắc chắn muốn xoá tài khoản nhân viên {staff.FullName} ({staff.Phone})?");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        string delName = staff.FullName;
        db.StaffMembers.Remove(staff);
        db.SaveChanges();
        AuditService.Log("Xoá tài khoản nhân viên", delName, "Đã xoá vĩnh viễn khỏi hệ thống");
        LoadStaff();
    }
}

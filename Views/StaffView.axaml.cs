using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;

namespace UniStayDesktop.Views;

public partial class StaffView : UserControl
{
    public StaffView()
    {
        InitializeComponent();
        LoadStaff();
    }

    private void LoadStaff()
    {
        using var db = new AppDbContext();
        var list = db.StaffMembers.OrderBy(s => s.Id).ToList();
        QuotaText.Text = $"{list.Count}/3 tài khoản theo gói Kinh doanh";
        StaffGrid.ItemsSource = list.Select((s, idx) => new
        {
            Index = idx + 1,
            s.Id,
            s.FullName,
            s.Phone,
            s.Role,
            s.AssignedProperties,
            StatusText = s.IsActive ? "✓ Hoạt động" : "🔒 Đã khoá",
            ToggleLockText = s.IsActive ? "Khoá" : "Mở",
            LastLoginStr = s.LastLogin.ToString("dd/MM/yyyy HH:mm")
        }).ToList();
    }

    private async void AddStaff_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var propNames = db.Properties.Select(p => p.Name).ToList();

        var dlg = new AddStaffDialog(propNames);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        db.StaffMembers.Add(new StaffMember
        {
            FullName = dlg.FullName,
            Phone = dlg.Phone,
            Password = string.IsNullOrEmpty(dlg.Password) ? "12345678" : dlg.Password,
            Role = dlg.Role,
            AssignedProperties = dlg.AssignedProperties,
            IsActive = dlg.IsActive,
            LastLogin = DateTime.Now
        });
        db.SaveChanges();
        LoadStaff();
    }

    private async void EditStaff_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var staff = db.StaffMembers.Find(id);
        if (staff == null) return;
        var propNames = db.Properties.Select(p => p.Name).ToList();

        var dlg = new AddStaffDialog(propNames, staff);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        staff.FullName = dlg.FullName;
        staff.Phone = dlg.Phone;
        if (!string.IsNullOrEmpty(dlg.Password)) staff.Password = dlg.Password;
        staff.Role = dlg.Role;
        staff.AssignedProperties = dlg.AssignedProperties;
        staff.IsActive = dlg.IsActive;
        db.SaveChanges();
        LoadStaff();
    }

    private void ToggleLock_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var staff = db.StaffMembers.Find(id);
        if (staff == null || staff.Phone == "0911112119") return; // Protect owner account
        staff.IsActive = !staff.IsActive;
        db.SaveChanges();
        LoadStaff();
    }

    private async void DeleteStaff_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var staff = db.StaffMembers.Find(id);
        if (staff == null || staff.Phone == "0911112119") return; // Protect owner account

        var confirm = new ConfirmDialog("Xoá nhân viên", $"Bạn có chắc chắn muốn xoá tài khoản nhân viên {staff.FullName} ({staff.Phone})?");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        db.StaffMembers.Remove(staff);
        db.SaveChanges();
        LoadStaff();
    }
}

using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class AddStaffDialog : Window
{
    private bool _isReady;

    public string FullName => (FullNameBox.Text ?? "").Trim();
    public string Phone => (PhoneBox.Text ?? "").Trim();
    public string Password => (PasswordBox.Text ?? "").Trim();
    public string Role => (RoleCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Vận hành";
    public string AssignedProperties => PropertyCombo.SelectedItem?.ToString() ?? "Tất cả cơ sở";
    public bool IsActive => ActiveCheck.IsChecked == true;

    public AddStaffDialog(List<string> propertyNames, StaffMember? existing = null)
    {
        InitializeComponent();

        var options = new List<string> { "Tất cả cơ sở" };
        options.AddRange(propertyNames);
        PropertyCombo.ItemsSource = options;
        PropertyCombo.SelectedIndex = 0;
        _isReady = true;

        if (existing != null)
        {
            Title = $"Cập nhật nhân viên · {existing.FullName}";
            TitleText.Text = $"Cập nhật nhân viên · {existing.FullName}";
            SubmitBtn.Content = "✓  Lưu thay đổi";

            FullNameBox.Text = existing.FullName;
            PhoneBox.Text = existing.Phone;
            PasswordBox.Text = string.IsNullOrEmpty(existing.Password) ? "12345678" : existing.Password;
            RoleCombo.SelectedIndex = existing.Role switch { "Quản lý" => 0, "Kế toán" => 1, _ => 2 };
            int pIdx = options.IndexOf(existing.AssignedProperties);
            PropertyCombo.SelectedIndex = pIdx >= 0 ? pIdx : 0;
            ActiveCheck.IsChecked = existing.IsActive;
        }

        UpdateRoleDesc();
        Opened += (_, _) => FullNameBox.Focus();
    }

    private void RoleCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isReady) UpdateRoleDesc();
    }

    private void UpdateRoleDesc()
    {
        RoleDescText.Text = Role switch
        {
            "Quản lý" => "Quản lý: Toàn quyền tất cả chức năng (Phòng, Khách thuê, Hoá đơn, Hợp đồng, Cư trú & PCCC, Sổ doanh thu & thuế, Cài đặt, Nhân viên).",
            "Kế toán" => "Kế toán: Truy cập Tổng quan, Scan công-tơ, Hoá đơn, Sổ doanh thu & thuế (không truy cập Cài đặt, Nhân viên, Hợp đồng).",
            _ => "Vận hành: Truy cập Tổng quan, Phòng & sơ đồ, Người thuê, Scan công-tơ, Cư trú & PCCC (không xem Sổ doanh thu & thuế, Cài đặt, Nhân viên)."
        };
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FullName) || string.IsNullOrWhiteSpace(Phone))
        {
            FullNameBox.Focus();
            return;
        }
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}

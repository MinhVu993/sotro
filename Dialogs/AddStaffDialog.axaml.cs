using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class AddStaffDialog : Window
{
    private readonly bool _isEditMode;
    private bool _isReady;

    public string FullName => (FullNameBox.Text ?? "").Trim();
    public string Phone => (PhoneBox.Text ?? "").Trim();
    public string Password => (PasswordBox.Text ?? "").Trim();
    public string Role => (RoleCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Vận hành";
    public string AssignedProperties => PropertyCombo.SelectedItem?.ToString() ?? "Tất cả cơ sở";
    public bool IsStaffActive => ActiveCheck.IsChecked == true;

    public AddStaffDialog(List<string> propertyNames, StaffMember? existing = null)
    {
        _isEditMode = existing != null;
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
            PasswordBox.Text = string.Empty;
            PasswordBox.Watermark = "Để trống nếu giữ nguyên mật khẩu";
            RoleCombo.SelectedIndex = existing.Role switch
            {
                "Chủ nhà" => 0,
                "Quản lý" => 1,
                "Kế toán" => 2,
                _ => 3
            };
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
            "Chủ nhà" => "Chủ nhà: Toàn quyền cao nhất trên tất cả cơ sở, cấu hình hệ thống, sao lưu/khôi phục và phân quyền nhân viên.",
            "Quản lý" => "Quản lý: Quản trị vận hành đầy đủ trong phạm vi cơ sở được giao (Phòng, Khách thuê, Hoá đơn, Hợp đồng, Cư trú & PCCC, Báo cáo).",
            "Kế toán" => "Kế toán: Truy cập Tổng quan, Thuê giờ, Scan công-tơ, Hoá đơn, Thu-Chi và Sổ doanh thu & thuế (không truy cập Cài đặt, Nhân viên, Hợp đồng).",
            _ => "Vận hành: Truy cập Tổng quan, Phòng & sơ đồ, Thuê giờ, Bảo trì, Người thuê, Scan công-tơ, Cư trú & PCCC (không xem Doanh thu/Thuế, Cài đặt, Nhân viên)."
        };
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FullName) || string.IsNullOrWhiteSpace(Phone))
        {
            ShowValidationError("Vui lòng nhập đầy đủ họ tên và số điện thoại.");
            FullNameBox.Focus();
            return;
        }

        if (!_isEditMode || !string.IsNullOrEmpty(Password))
        {
            if (!PasswordHasher.ValidatePasswordStrength(Password, out string err))
            {
                ShowValidationError(err);
                PasswordBox.Focus();
                return;
            }
        }

        Close(true);
    }

    private void ShowValidationError(string message)
    {
        ValidationErrorText.Text = message;
        ValidationErrorText.IsVisible = true;
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}

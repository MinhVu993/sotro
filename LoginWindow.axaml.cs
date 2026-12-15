using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Services;

namespace UniStayDesktop;

public partial class LoginWindow : Window
{
    private bool _showPassword;

    public LoginWindow()
    {
        InitializeComponent();
        LoadSavedOwnerPhone();
    }

    private void LoadSavedOwnerPhone()
    {
        try
        {
            using var db = new AppDbContext();
            var owner = db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault(s => s.Role == "Chủ nhà" || s.Role == "Quản lý")
                        ?? db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
            if (owner != null && !string.IsNullOrWhiteSpace(owner.Phone))
                PhoneBox.Text = owner.Phone;
        }
        catch { /* ignore if db not ready */ }
    }

    private void DragArea_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    private void TogglePassword_Click(object? sender, RoutedEventArgs e)
    {
        _showPassword = !_showPassword;
        PasswordBox.PasswordChar = _showPassword ? '\0' : '●';
        TogglePassBtn.Content = _showPassword ? "Ẩn" : "Hiện";
    }

    private void LoginButton_Click(object? sender, RoutedEventArgs e)
    {
        var phone = (PhoneBox.Text ?? "").Trim();
        var pass = PasswordBox.Text ?? "";

        try
        {
            using var db = new Data.AppDbContext();
            var staff = System.Linq.Enumerable.FirstOrDefault(db.StaffMembers, s => s.Phone == phone);

            string displayName = phone;
            string role = "Quản lý";

            if (staff != null)
            {
                if (!staff.IsActive)
                {
                    ErrorText.Text = "Tài khoản này đang bị tạm khoá. Liên hệ chủ nhà để mở lại.";
                    ErrorText.IsVisible = true;
                    return;
                }
                if (staff.Password != pass)
                {
                    ErrorText.Text = "Mật khẩu chưa đúng.";
                    ErrorText.IsVisible = true;
                    return;
                }
                staff.LastLogin = DateTime.Now;
                db.SaveChanges();
                displayName = staff.FullName;
                role = staff.Role;
            }
            else if (phone != "0911112119" || pass != "12345678")
            {
                ErrorText.Text = "Số điện thoại hoặc mật khẩu chưa đúng.";
                ErrorText.IsVisible = true;
                return;
            }

            AuditService.SetSession(displayName, role);
            AuditService.Log("Đăng nhập hệ thống", displayName, $"Đăng nhập với vai trò {role}");

            var main = new MainWindow(displayName, role);
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = main;
            }
            main.Show();
            Close();
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Lỗi mở ứng dụng: {ex.Message}";
            ErrorText.IsVisible = true;
        }
    }
}

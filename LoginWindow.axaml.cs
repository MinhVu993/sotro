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
        LoadBrandingInfo();

        Opened += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(PhoneBox.Text))
                PhoneBox.Focus();
            else
                PasswordBox.Focus();
        };
    }

    private void LoadBrandingInfo()
    {
        try
        {
            AppVersionText.Text = $"Sổ Trọ Desktop · v{AutoUpdateService.GetCurrentAppVersion()}";
            var lic = LicenseService.GetCurrentStatus();
            LicenseHintText.Text = lic.IsTrial
                ? (lic.IsValid ? $"Dùng thử còn {lic.DaysRemaining} ngày · Dữ liệu lưu cục bộ" : "Đã hết hạn dùng thử · Cần kích hoạt")
                : $"{lic.PlanName} · Dữ liệu lưu cục bộ";
        }
        catch { /* ignore */ }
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

    private void Input_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (ErrorBanner.IsVisible)
            ErrorBanner.IsVisible = false;
    }

    private void TogglePassword_Click(object? sender, RoutedEventArgs e)
    {
        _showPassword = !_showPassword;
        PasswordBox.PasswordChar = _showPassword ? '\0' : '●';
        EyeOpenIcon.IsVisible = !_showPassword;
        EyeClosedIcon.IsVisible = _showPassword;
    }

    private void LoginButton_Click(object? sender, RoutedEventArgs e)
    {
        var phone = (PhoneBox.Text ?? "").Trim();
        var pass = PasswordBox.Text ?? "";

        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrEmpty(pass))
        {
            ShowError("Vui lòng nhập đầy đủ số điện thoại và mật khẩu.");
            return;
        }

        if (!SessionService.CheckLoginAllowed(phone, out var remaining))
        {
            int secs = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
            ShowError($"Tài khoản tạm khoá do đăng nhập sai nhiều lần. Vui lòng thử lại sau {secs} giây.");
            return;
        }

        try
        {
            using var db = new AppDbContext();
            var staff = db.StaffMembers.FirstOrDefault(s => s.Phone == phone);

            if (staff == null)
            {
                HandleFailedLogin(phone, "Số điện thoại không tồn tại");
                return;
            }

            if (!staff.IsActive)
            {
                AuditService.SetSession(staff.FullName, staff.Role);
                AuditService.Log("Đăng nhập thất bại", AuditService.MaskPhone(phone), "Tài khoản đang bị tạm khoá");
                ShowError("Tài khoản này đang bị tạm khoá. Liên hệ chủ nhà để mở lại.");
                return;
            }

            if (!PasswordHasher.VerifyPassword(pass, staff.Password, out bool needsRehash))
            {
                HandleFailedLogin(phone, "Sai mật khẩu");
                return;
            }

            if (needsRehash)
            {
                staff.Password = PasswordHasher.HashPassword(pass);
            }

            staff.LastLogin = DateTime.Now;
            db.SaveChanges();

            SessionService.StartSession(staff);

            var main = new MainWindow(SessionService.CurrentUserName, SessionService.CurrentRole);
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = main;
            }
            main.Show();
            Close();
        }
        catch (Exception ex)
        {
            ShowError($"Lỗi mở ứng dụng: {ex.Message}");
        }
    }

    private void HandleFailedLogin(string phone, string internalReason)
    {
        var (failedCount, lockout) = SessionService.RecordFailedLogin(phone);
        AuditService.SetSession("Khách đăng nhập", "Chưa xác thực");
        AuditService.Log("Đăng nhập thất bại", AuditService.MaskPhone(phone), $"Lần sai #{failedCount} ({internalReason})");

        if (lockout > TimeSpan.Zero)
        {
            ShowError($"Bạn đã đăng nhập sai {failedCount} lần. Tạm khoá {(int)lockout.TotalSeconds} giây.");
        }
        else
        {
            int left = Math.Max(0, SessionService.MaxFailedAttempts - failedCount);
            ShowError($"Số điện thoại hoặc mật khẩu chưa đúng. (Còn {left} lần thử)");
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.IsVisible = true;
    }
}

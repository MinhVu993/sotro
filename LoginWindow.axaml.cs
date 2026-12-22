using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop;

public partial class LoginWindow : Window
{
    private bool _showPassword;
    private bool _isFirstRunSetup;

    public LoginWindow()
    {
        InitializeComponent();
        InitializeAuthMode();
        LoadBrandingInfo();

        Opened += (_, _) =>
        {
            if (_isFirstRunSetup)
                SetupFullNameBox.Focus();
            else if (string.IsNullOrWhiteSpace(PhoneBox.Text))
                PhoneBox.Focus();
            else
                PasswordBox.Focus();
        };
    }

    private void InitializeAuthMode()
    {
        try
        {
            using var db = new AppDbContext();
            if (!db.StaffMembers.Any())
            {
                _isFirstRunSetup = true;
                LoginFormPanel.IsVisible = false;
                SetupFormPanel.IsVisible = true;
                LoginSubmitBtn.IsDefault = false;
                SetupSubmitBtn.IsDefault = true;
                FooterHintText.Text = "Mật khẩu được mã hoá PBKDF2-SHA256 · Lưu cục bộ trên máy";
                return;
            }

            var owner = db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault(s => s.Role == "Chủ nhà" || s.Role == "Quản lý")
                        ?? db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
            if (owner != null && !string.IsNullOrWhiteSpace(owner.Phone))
                PhoneBox.Text = owner.Phone;
        }
        catch { /* ignore if db not ready */ }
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

    private void SetupInput_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (SetupErrorBanner.IsVisible)
            SetupErrorBanner.IsVisible = false;
    }

    private void SetupButton_Click(object? sender, RoutedEventArgs e)
    {
        var fullName = (SetupFullNameBox.Text ?? "").Trim();
        var phone = (SetupPhoneBox.Text ?? "").Trim();
        var pass = SetupPasswordBox.Text ?? "";
        var confirmPass = SetupConfirmPasswordBox.Text ?? "";

        if (string.IsNullOrWhiteSpace(fullName))
        {
            ShowSetupError("Vui lòng nhập họ và tên chủ nhà.");
            SetupFullNameBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(phone) || phone.Length < 9 || !phone.All(char.IsDigit))
        {
            ShowSetupError("Vui lòng nhập số điện thoại hợp lệ (tối thiểu 9 chữ số).");
            SetupPhoneBox.Focus();
            return;
        }

        if (pass.Length < 6)
        {
            ShowSetupError("Mật khẩu phải có ít nhất 6 ký tự.");
            SetupPasswordBox.Focus();
            return;
        }

        if (pass != confirmPass)
        {
            ShowSetupError("Mật khẩu xác nhận không khớp.");
            SetupConfirmPasswordBox.Focus();
            return;
        }

        try
        {
            using var db = new AppDbContext();
            if (db.StaffMembers.Any(s => s.Phone == phone))
            {
                ShowSetupError("Số điện thoại này đã được đăng ký.");
                return;
            }

            var owner = new StaffMember
            {
                FullName = fullName,
                Phone = phone,
                Password = PasswordHasher.HashPassword(pass),
                Role = "Chủ nhà",
                AssignedProperties = "Tất cả cơ sở",
                IsActive = true,
                LastLogin = DateTime.Now
            };

            db.StaffMembers.Add(owner);
            db.SaveChanges();

            SessionService.StartSession(owner);
            AuditService.Log("Thiết lập lần đầu", AuditService.MaskPhone(phone), $"Đăng ký tài khoản Chủ nhà: {fullName}");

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
            ShowSetupError($"Lỗi tạo tài khoản: {ex.Message}");
        }
    }

    private void ShowSetupError(string message)
    {
        SetupErrorText.Text = message;
        SetupErrorBanner.IsVisible = true;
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

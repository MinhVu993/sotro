using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using UniStayDesktop.Views;

namespace UniStayDesktop;

public partial class MainWindow : Window
{
    private List<Property> _properties = new();
    private int _currentPropertyId;
    private string _currentPage = "Dashboard";
    private bool _isLoadingProperties;
    private Button[] _navButtons = Array.Empty<Button>();

    private readonly string _userRole;
    private readonly AutoUpdateService _autoUpdate = AutoUpdateService.Shared;
    private UpdateCheckResult? _pendingUpdate;
    private string? _lastPromptedVersion;
    private Timer? _updateCheckTimer;
    private bool _isLoggingOut;
    private bool _trialExpiredPrompted;

    public MainWindow(string userDisplayName = "0911112119", string role = "Quản lý")
    {
        _userRole = role;
        InitializeComponent();
        UserNameText.Text = $"{userDisplayName} · {role}";
        VersionFooterText.Text = $"Sổ Trọ v{AutoUpdateService.GetCurrentAppVersion()} · Avalonia Fluent UI (.NET 9)";
        _navButtons = new[] { NavDashboard, NavRooms, NavHourly, NavTenants, NavMeters, NavInvoices, NavExpenses, NavContracts, NavOperations, NavCompliance, NavRevenue, NavProperties, NavSettings, NavStaff };
        ApplyRolePermissions(role);
        RefreshLicenseSidebar();
        LoadProperties();
        NavigateTo("Dashboard");

        Opened += (_, _) =>
        {
            StartAutoUpdateMonitor();
            CheckTrialExpirationOnStartup();
        };
        Closed += (_, _) =>
        {
            _updateCheckTimer?.Dispose();
            if (!_isLoggingOut)
                AutoBackupService.RunOnAppExitIfEnabled();
        };
        KeyDown += MainWindow_KeyDown;
    }

    private void RefreshLicenseSidebar()
    {
        var lic = LicenseService.GetCurrentStatus();
        SidebarPlanTitle.Text = lic.PlanName;
        SidebarPlanSub.Text = lic.ClockRollbackDetected
            ? $"{lic.ExpiryLabel} (Kiểm tra đồng hồ máy tính)"
            : lic.ExpiryLabel;
        SidebarPlanBtn.Content = lic.IsTrial ? "Kích hoạt Bản quyền" : "Thông tin Bản quyền";
    }

    private async void CheckTrialExpirationOnStartup()
    {
        if (_trialExpiredPrompted) return;
        var lic = LicenseService.GetCurrentStatus();
        if (!lic.IsValid)
        {
            _trialExpiredPrompted = true;
            StatusText.Text = "Hết hạn dùng thử 15 ngày — Vui lòng kích hoạt bản quyền để tiếp tục sử dụng đầy đủ.";
            var dlg = new LicenseDialog();
            if (await dlg.ShowDialog<bool>(this))
            {
                RefreshLicenseSidebar();
                StatusText.Text = "Đã cập nhật trạng thái bản quyền Sổ Trọ!";
            }
        }
    }

#if DEBUG
    private bool _isCapturingScreenshots;

    private async void MainWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift) && !_isCapturingScreenshots)
        {
            e.Handled = true;
            await CaptureAllMarketingScreenshotsAsync();
        }
    }

    private async Task CaptureAllMarketingScreenshotsAsync()
    {
        _isCapturingScreenshots = true;
        var prevPage = _currentPage;
        var prevState = WindowState;
        var prevWidth = Width;
        var prevHeight = Height;
        var prevPos = Position;

        var outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "SoTro_Screenshots");
        Directory.CreateDirectory(outDir);

        try
        {
            // Fit window generously on screen so no table column or card is clipped
            WindowState = WindowState.Normal;
            var screen = Screens.Primary;
            double scale = RenderScaling;
            double maxW = screen != null ? (screen.WorkingArea.Width / scale) - 24 : 1520;
            double maxH = screen != null ? (screen.WorkingArea.Height / scale) - 24 : 920;
            Width = Math.Min(1520, Math.Max(1280, maxW));
            Height = Math.Min(920, Math.Max(780, maxH));
            if (screen != null)
            {
                int pxW = (int)(Width * scale);
                int pxH = (int)(Height * scale);
                Position = new PixelPoint(
                    screen.WorkingArea.X + Math.Max(0, (screen.WorkingArea.Width - pxW) / 2),
                    screen.WorkingArea.Y + Math.Max(0, (screen.WorkingArea.Height - pxH) / 2));
            }

            var pages = new (string Key, string FileName, bool HasWebView)[]
            {
                ("Dashboard",  "01_TongQuan.png",        true),
                ("Rooms",      "02_PhongVaSoDo.png",     false),
                ("Hourly",     "03_ThueGioNhaNghi.png",  false),
                ("Tenants",    "04_NguoiThue.png",       false),
                ("Meters",     "05_ScanCongTo.png",      false),
                ("Invoices",   "06_HoaDon.png",          false),
                ("Expenses",   "07_ThuChiLai.png",       false),
                ("Contracts",  "08_HopDong.png",         false),
                ("Operations", "09_BaoTriCoc.png",       false),
                ("Compliance", "10_CuTruPCCC.png",       false),
                ("Revenue",    "11_SoDoanhThuThue.png",  true),
                ("Staff",      "12_NhanVien.png",        false),
                ("Settings",   "13_CaiDat.png",          false)
            };

            for (int i = 0; i < pages.Length; i++)
            {
                var (key, fileName, hasWebView) = pages[i];
                StatusText.Text = $"Đang chụp ảnh quảng cáo ({i + 1}/{pages.Length}): {fileName}...";
                NavigateTo(key);

                // Wait for layout, DataGrid pagination, and ECharts WebView2 rendering
                await Task.Delay(hasWebView ? 1500 : 450);
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);

                var filePath = Path.Combine(outDir, fileName);
                if (hasWebView)
                {
                    CaptureClientAreaFromScreen(filePath);
                }
                else
                {
                    CaptureControlRetina(this, filePath);
                }
            }

            StatusText.Text = $"✓ Đã xuất {pages.Length} ảnh quảng cáo nét cao vào Desktop\\SoTro_Screenshots";
            Process.Start(new ProcessStartInfo("explorer.exe", outDir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Lỗi chụp ảnh: {ex.Message}";
        }
        finally
        {
            NavigateTo(prevPage);
            WindowState = prevState;
            if (prevState == WindowState.Normal)
            {
                Width = prevWidth;
                Height = prevHeight;
                Position = prevPos;
            }
            _isCapturingScreenshots = false;
        }
    }

    private static void CaptureControlRetina(Control target, string filePath)
    {
        double w = target.Bounds.Width;
        double h = target.Bounds.Height;
        if (w <= 0 || h <= 0) return;

        // 2x Retina (192 DPI) for crisp marketing PNGs
        var pixelSize = new PixelSize((int)Math.Round(w * 2), (int)Math.Round(h * 2));
        using var rtb = new RenderTargetBitmap(pixelSize, new Vector(192, 192));
        rtb.Render(target);
        rtb.Save(filePath);
    }

    private void CaptureClientAreaFromScreen(string filePath)
    {
        var topLeft = this.PointToScreen(new Point(0, 0));
        double scale = RenderScaling;
        int w = Math.Max(1, (int)Math.Round(ClientSize.Width * scale));
        int h = Math.Max(1, (int)Math.Round(ClientSize.Height * scale));

        using var bmp = new System.Drawing.Bitmap(w, h);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(topLeft.X, topLeft.Y, 0, 0, new System.Drawing.Size(w, h));
        }
        bmp.Save(filePath, System.Drawing.Imaging.ImageFormat.Png);
    }
#else
    private void MainWindow_KeyDown(object? sender, KeyEventArgs e) { }
#endif

    private void ApplyRolePermissions(string role)
    {
        NavDashboard.IsVisible = SessionService.HasPermission(role, AppPermission.ViewDashboard);
        NavRooms.IsVisible = SessionService.HasPermission(role, AppPermission.ManageRooms);
        NavHourly.IsVisible = SessionService.HasPermission(role, AppPermission.ManageHourlyStays);
        NavOperations.IsVisible = SessionService.HasPermission(role, AppPermission.ManageOperations);
        NavTenants.IsVisible = SessionService.HasPermission(role, AppPermission.ManageTenants);
        NavContracts.IsVisible = SessionService.HasPermission(role, AppPermission.ManageContracts);
        NavCompliance.IsVisible = SessionService.HasPermission(role, AppPermission.ManageCompliance);
        NavMeters.IsVisible = SessionService.HasPermission(role, AppPermission.ManageMeters);
        NavInvoices.IsVisible = SessionService.HasPermission(role, AppPermission.ManageInvoices);
        NavExpenses.IsVisible = SessionService.HasPermission(role, AppPermission.ManageExpenses);
        NavRevenue.IsVisible = SessionService.HasPermission(role, AppPermission.ViewRevenue);
        NavProperties.IsVisible = SessionService.HasPermission(role, AppPermission.ManageProperties);
        TopManagePropsBtn.IsVisible = SessionService.HasPermission(role, AppPermission.ManageProperties);
        NavSettings.IsVisible = SessionService.HasPermission(role, AppPermission.ManageSettings);
        NavStaff.IsVisible = SessionService.HasPermission(role, AppPermission.ManageStaff);
    }

    private void LoadProperties(int? selectPropertyId = null)
    {
        _isLoadingProperties = true;
        using var db = new AppDbContext();
        var allProps = db.Properties.OrderBy(p => p.Id).ToList();
        _properties = SessionService.IsAuthenticated
            ? SessionService.FilterAllowedProperties(allProps)
            : allProps;
        PropertyCombo.ItemsSource = _properties;
        if (_properties.Any())
        {
            int targetIdx = selectPropertyId.HasValue
                ? _properties.FindIndex(p => p.Id == selectPropertyId.Value)
                : 0;
            if (targetIdx < 0) targetIdx = 0;

            PropertyCombo.SelectedIndex = targetIdx;
            _currentPropertyId = _properties[targetIdx].Id;
            StatusText.Text = $"Cơ sở đang chọn: {_properties[targetIdx].Name} · SQLite (unistay.db)";
        }
        else
        {
            _currentPropertyId = 0;
            StatusText.Text = "Tài khoản chưa được phân quyền cơ sở nào. Liên hệ chủ nhà để cấp quyền.";
        }
        _isLoadingProperties = false;
    }

    private void PropertyCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingProperties) return;
        if (PropertyCombo.SelectedItem is Property prop)
        {
            _currentPropertyId = prop.Id;
            StatusText.Text = $"Cơ sở đang chọn: {prop.Name} · SQLite (unistay.db)";
            NavigateTo(_currentPage);
        }
    }

    private void Nav_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string page)
            NavigateTo(page);
    }

    public void NavigateTo(string page)
    {
        if (SessionService.IsAuthenticated && !SessionService.CanAccessPage(page))
        {
            StatusText.Text = $"Bạn không có quyền truy cập chức năng này ({_userRole}).";
            AuditService.Log("Từ chối truy cập", page, $"Vai trò {_userRole} không được phép mở màn hình {page}", _currentPropertyId);
            return;
        }

        _currentPage = page;
        if (_currentPropertyId == 0) return;

        foreach (var b in _navButtons)
            b.Classes.Set("active", b.Tag as string == page);

        try
        {
            MainContentHost.Content = page switch
            {
                "Dashboard" => new DashboardView(_currentPropertyId, NavigateTo),
                "Rooms" => new RoomsView(_currentPropertyId),
                "Hourly" => new HourlyStaysView(_currentPropertyId),
                "Tenants" => new TenantsView(_currentPropertyId),
                "Meters" => new MetersView(_currentPropertyId),
                "Invoices" => new InvoicesView(_currentPropertyId),
                "Expenses" => new ExpensesView(_currentPropertyId),
                "Contracts" => new ContractsView(_currentPropertyId),
                "Operations" => new OperationsView(_currentPropertyId),
                "Compliance" => new ComplianceView(_currentPropertyId),
                "Revenue" => new RevenueView(_currentPropertyId),
                "Properties" => new PropertiesView(_currentPropertyId, OnPropertiesUpdated),
                "Settings" => new SettingsView(_currentPropertyId),
                "Staff" => new StaffView(),
                _ => new DashboardView(_currentPropertyId, NavigateTo)
            };
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Lỗi mở trang {page}: {ex.Message}";
        }
    }

    private void OpenPropertiesManager_Click(object? sender, RoutedEventArgs e) => NavigateTo("Properties");

    private void OnPropertiesUpdated(int selectedPropertyId)
    {
        LoadProperties(selectedPropertyId);
    }

    private async void UpgradePlan_Click(object? sender, RoutedEventArgs e)
    {
        var dlg = new LicenseDialog();
        if (await dlg.ShowDialog<bool>(this))
        {
            RefreshLicenseSidebar();
            StatusText.Text = "Đã cập nhật trạng thái bản quyền Sổ Trọ!";
        }
    }

    private void StartAutoUpdateMonitor()
    {
        _ = CheckForUpdatesBackgroundAsync(openModal: true);
        _updateCheckTimer = new Timer(_ =>
        {
            _ = CheckForUpdatesBackgroundAsync(openModal: false);
        }, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
    }

    private async Task CheckForUpdatesBackgroundAsync(bool openModal)
    {
        try
        {
            var cfg = _autoUpdate.LoadConfig();
            if (!cfg.AutoCheckOnStartup || string.IsNullOrWhiteSpace(cfg.FeedUrl))
                return;

            var res = await _autoUpdate.CheckForUpdateAsync(cfg.FeedUrl, null, cfg.ForceMandatory);
            if (res.Success && res.UpdateAvailable)
            {
                await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    ShowUpdateBannerFor(res);
                    if ((openModal || res.IsMandatory) && _lastPromptedVersion != res.LatestVersion)
                    {
                        _lastPromptedVersion = res.LatestVersion;
                        var dlg = new UpdateDialog(res, _autoUpdate);
                        await dlg.ShowDialog(this);
                    }
                });
            }
        }
        catch
        {
        }
    }

    private void ShowUpdateBannerFor(UpdateCheckResult res)
    {
        _pendingUpdate = res;
        UpdateBannerText.Text = $"Đã có phiên bản mới Sổ Trọ v{res.LatestVersion} (hiện tại v{res.CurrentVersion})";
        DismissUpdateBannerBtn.IsVisible = !res.IsMandatory;
        UpdateBanner.IsVisible = true;
    }

    private async void CheckUpdates_Click(object? sender, RoutedEventArgs e)
    {
        CheckUpdatesBtn.IsEnabled = false;
        var prevStatus = StatusText.Text;
        StatusText.Text = "Đang kiểm tra bản cập nhật mới...";

        try
        {
            var cfg = _autoUpdate.LoadConfig();
            if (string.IsNullOrWhiteSpace(cfg.FeedUrl))
            {
                StatusText.Text = "Chưa cấu hình nguồn cập nhật (update.json).";
                var diag = new UpdateDialog(_autoUpdate,
                    $"Phiên bản hiện tại: v{AutoUpdateService.GetCurrentAppVersion()}\n" +
                    "Chưa cấu hình đường dẫn update.json.\n" +
                    "Bạn có thể nhập URL HTTP/HTTPS hoặc chọn tệp update.json từ thư mục mạng LAN / máy tính ngay bên trên.");
                await diag.ShowDialog(this);
                if (diag.DiscoveredUpdate is { UpdateAvailable: true } found)
                    ShowUpdateBannerFor(found);
                return;
            }

            var res = await _autoUpdate.CheckForUpdateAsync(cfg.FeedUrl, null, cfg.ForceMandatory);
            if (!res.Success)
            {
                StatusText.Text = $"Kiểm tra cập nhật thất bại: {res.ErrorMessage}";
                var diag = new UpdateDialog(_autoUpdate,
                    $"Không thể kiểm tra cập nhật từ:\n{cfg.FeedUrl}\n\nLỗi: {res.ErrorMessage}");
                await diag.ShowDialog(this);
                if (diag.DiscoveredUpdate is { UpdateAvailable: true } found)
                    ShowUpdateBannerFor(found);
                return;
            }

            if (res.UpdateAvailable)
            {
                ShowUpdateBannerFor(res);
                StatusText.Text = $"Phát hiện bản cập nhật mới v{res.LatestVersion}.";
                var dlg = new UpdateDialog(res, _autoUpdate);
                await dlg.ShowDialog(this);
            }
            else
            {
                UpdateBanner.IsVisible = false;
                StatusText.Text = $"Sổ Trọ v{res.CurrentVersion} đang là phiên bản mới nhất.";
                var diag = new UpdateDialog(_autoUpdate,
                    $"Trạng thái:    Đang sử dụng phiên bản mới nhất ✓\n" +
                    $"Hiện tại:      v{res.CurrentVersion}\n" +
                    $"Mới nhất:      v{res.LatestVersion}\n" +
                    $"Nguồn:         {cfg.FeedUrl}");
                await diag.ShowDialog(this);
                if (diag.DiscoveredUpdate is { UpdateAvailable: true } found)
                    ShowUpdateBannerFor(found);
            }
        }
        finally
        {
            CheckUpdatesBtn.IsEnabled = true;
            if (string.IsNullOrEmpty(StatusText.Text))
                StatusText.Text = prevStatus;
        }
    }

    private async void OpenPendingUpdate_Click(object? sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null) return;
        var dlg = new UpdateDialog(_pendingUpdate, _autoUpdate);
        await dlg.ShowDialog(this);
    }

    private void DismissUpdateBanner_Click(object? sender, RoutedEventArgs e)
    {
        if (_pendingUpdate?.IsMandatory == true) return;
        UpdateBanner.IsVisible = false;
    }

    private void Logout_Click(object? sender, RoutedEventArgs e)
    {
        _isLoggingOut = true;
        SessionService.EndSession();
        var login = new LoginWindow();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = login;
        }
        login.Show();
        Close();
    }
}

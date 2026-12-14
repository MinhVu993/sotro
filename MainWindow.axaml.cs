using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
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

    public MainWindow(string userDisplayName = "0911112119", string role = "Quản lý")
    {
        _userRole = role;
        InitializeComponent();
        UserNameText.Text = $"{userDisplayName} · {role}";
        VersionFooterText.Text = $"Sổ Trọ v{AutoUpdateService.GetCurrentAppVersion()} · Avalonia Fluent UI (.NET 9)";
        _navButtons = new[] { NavDashboard, NavRooms, NavHourly, NavTenants, NavMeters, NavInvoices, NavExpenses, NavContracts, NavOperations, NavCompliance, NavRevenue, NavSettings, NavStaff };
        ApplyRolePermissions(role);
        LoadProperties();
        NavigateTo("Dashboard");

        Opened += (_, _) => StartAutoUpdateMonitor();
        Closed += (_, _) => _updateCheckTimer?.Dispose();
    }

    private void ApplyRolePermissions(string role)
    {
        if (role == "Kế toán")
        {
            NavRooms.IsVisible = false;
            NavTenants.IsVisible = false;
            NavContracts.IsVisible = false;
            NavOperations.IsVisible = false;
            NavCompliance.IsVisible = false;
            NavSettings.IsVisible = false;
            NavStaff.IsVisible = false;
        }
        else if (role == "Vận hành")
        {
            NavInvoices.IsVisible = false;
            NavExpenses.IsVisible = false;
            NavContracts.IsVisible = false;
            NavRevenue.IsVisible = false;
            NavSettings.IsVisible = false;
            NavStaff.IsVisible = false;
        }
    }

    private void LoadProperties()
    {
        _isLoadingProperties = true;
        using var db = new AppDbContext();
        _properties = db.Properties.ToList();
        PropertyCombo.ItemsSource = _properties;
        if (_properties.Any())
        {
            PropertyCombo.SelectedIndex = 0;
            _currentPropertyId = _properties[0].Id;
            StatusText.Text = $"Cơ sở đang chọn: {_properties[0].Name} · SQLite (unistay.db)";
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

    private void AddProperty_Click(object? sender, RoutedEventArgs e)
    {
        using var db = new AppDbContext();
        int idx = db.Properties.Count() + 1;
        db.Properties.Add(new Property { Name = $"Cơ sở mới #{idx}", Code = $"C{idx}", Address = "TP. Hồ Chí Minh" });
        db.SaveChanges();
        LoadProperties();
        PropertyCombo.SelectedIndex = _properties.Count - 1;
        StatusText.Text = $"Đã tạo cơ sở mới #{idx}.";
    }

    private void UpgradePlan_Click(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Bạn đang dùng thử gói Kinh doanh (tối đa 3 nhân viên, không giới hạn phòng) đến 29/12/2026.";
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
        var login = new LoginWindow();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = login;
        }
        login.Show();
        Close();
    }
}

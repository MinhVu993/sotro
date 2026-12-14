using System;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class UpdateDialog : Window
{
    private readonly AutoUpdateService _updater;
    private UpdateCheckResult? _updateInfo;
    private readonly CancellationTokenSource _cts = new();
    private bool _allowClose = true;
    private bool _isDownloading;

    public UpdateCheckResult? DiscoveredUpdate => _updateInfo;

    /// <summary>
    /// Mở ở chế độ đã phát hiện phiên bản mới (hiển thị Release Notes + tải & cập nhật ngay).
    /// </summary>
    public UpdateDialog(UpdateCheckResult info, AutoUpdateService updater)
    {
        _updater = updater;
        _updateInfo = info;
        InitializeComponent();
        SetupUpdateMode(info);
    }

    /// <summary>
    /// Mở ở chế độ chẩn đoán / kiểm tra cập nhật thủ công.
    /// </summary>
    public UpdateDialog(AutoUpdateService updater, string? initialDiagnosticMessage = null)
    {
        _updater = updater;
        InitializeComponent();
        SetupDiagnosticsMode(initialDiagnosticMessage);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            return;
        }
        _cts.Cancel();
        base.OnClosing(e);
    }

    private void SetupUpdateMode(UpdateCheckResult info)
    {
        _updateInfo = info;
        _allowClose = !info.IsMandatory;

        HeaderTitleText.Text = $"Cập nhật phần mềm  |  v{info.CurrentVersion} → v{info.LatestVersion}";
        MandatoryBadge.IsVisible = info.IsMandatory;

        UpdatePanel.IsVisible = true;
        DiagPanel.IsVisible = false;

        ReleaseNotesBox.Text = string.IsNullOrWhiteSpace(info.ReleaseNotes)
            ? "Cải thiện hiệu năng, giao diện và sửa lỗi mới nhất."
            : info.ReleaseNotes;
        PackageSourceText.Text = $"Gói cài đặt: {info.PackageSource ?? "(chưa chỉ định)"}";
        Sha256InfoText.Text = string.IsNullOrWhiteSpace(info.ExpectedSha256)
            ? "SHA-256: không kiểm tra"
            : $"SHA-256: {info.ExpectedSha256}";

        SecondaryBtn.Content = "Để sau";
        SecondaryBtn.IsVisible = !info.IsMandatory;
        PrimaryBtn.Content = "⬇  Tải & Cập nhật ngay";
        PrimaryBtn.IsEnabled = true;
    }

    private void SetupDiagnosticsMode(string? initialMessage)
    {
        _allowClose = true;
        var currentVer = AutoUpdateService.GetCurrentAppVersion();
        var cfg = _updater.LoadConfig();

        HeaderTitleText.Text = $"Kiểm tra cập nhật  |  v{currentVer}";
        MandatoryBadge.IsVisible = false;

        UpdatePanel.IsVisible = false;
        DiagPanel.IsVisible = true;

        FeedUrlBox.Text = cfg.FeedUrl;
        DiagMessageBox.Text = string.IsNullOrWhiteSpace(initialMessage)
            ? $"Phiên bản hiện tại: v{currentVer}\nNhập đường dẫn update.json (HTTP/HTTPS hoặc thư mục LAN) rồi bấm \"Lưu & Kiểm tra\"."
            : initialMessage;

        SecondaryBtn.Content = "Đóng";
        SecondaryBtn.IsVisible = true;
        PrimaryBtn.Content = "Lưu & Kiểm tra";
        PrimaryBtn.IsEnabled = true;
    }

    private async void BrowseFeed_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn tệp update.json",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Update Manifest (update.json)") { Patterns = new[] { "*.json" } }
            }
        });
        if (files.Count > 0)
        {
            FeedUrlBox.Text = files[0].Path.LocalPath;
        }
    }

    private void SecondaryBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (_isDownloading)
        {
            _cts.Cancel();
            return;
        }
        _allowClose = true;
        Close();
    }

    private async void PrimaryBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (UpdatePanel.IsVisible && _updateInfo is not null)
        {
            await DownloadAndApplyAsync(_updateInfo);
        }
        else
        {
            await SaveAndCheckFeedAsync();
        }
    }

    private async System.Threading.Tasks.Task SaveAndCheckFeedAsync()
    {
        var url = (FeedUrlBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            DiagStatusText.Foreground = new SolidColorBrush(Color.Parse("#BE123C"));
            DiagStatusText.Text = "Vui lòng nhập đường dẫn update.json trước khi kiểm tra.";
            DiagStatusText.IsVisible = true;
            return;
        }

        PrimaryBtn.IsEnabled = false;
        DiagStatusText.Foreground = new SolidColorBrush(Color.Parse("#52525B"));
        DiagStatusText.Text = "Đang kiểm tra phiên bản mới...";
        DiagStatusText.IsVisible = true;

        try
        {
            var existing = _updater.LoadConfig();
            _updater.SaveConfig(new UpdatePolicyConfig(url, existing.AutoCheckOnStartup, existing.ForceMandatory));

            var res = await _updater.CheckForUpdateAsync(url, null, existing.ForceMandatory, _cts.Token);
            if (!res.Success)
            {
                DiagMessageBox.Text = $"Lỗi kiểm tra cập nhật:\nNguồn: {url}\nChi tiết: {res.ErrorMessage}";
                DiagStatusText.Foreground = new SolidColorBrush(Color.Parse("#BE123C"));
                DiagStatusText.Text = "Không thể đọc thông tin bản cập nhật.";
                return;
            }

            if (res.UpdateAvailable)
            {
                DiagStatusText.IsVisible = false;
                SetupUpdateMode(res);
                return;
            }

            DiagMessageBox.Text =
                $"Trạng thái:    Đang sử dụng phiên bản mới nhất ✓\n" +
                $"Hiện tại:      v{res.CurrentVersion}\n" +
                $"Mới nhất:      v{res.LatestVersion}\n" +
                $"Nguồn:         {url}";
            DiagStatusText.Foreground = new SolidColorBrush(Color.Parse("#1D4B32"));
            DiagStatusText.Text = $"✓ Sổ Trọ v{res.CurrentVersion} đang là bản mới nhất.";
        }
        catch (Exception ex)
        {
            DiagStatusText.Foreground = new SolidColorBrush(Color.Parse("#BE123C"));
            DiagStatusText.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            PrimaryBtn.IsEnabled = true;
        }
    }

    private async System.Threading.Tasks.Task DownloadAndApplyAsync(UpdateCheckResult info)
    {
        _isDownloading = true;
        PrimaryBtn.IsEnabled = false;
        DownloadProgressBar.IsVisible = true;
        DownloadProgressBar.Value = 0;
        DownloadStatusText.IsVisible = true;
        DownloadStatusText.Foreground = new SolidColorBrush(Color.Parse("#3F3F46"));
        DownloadStatusText.Text = "Đang chuẩn bị tải xuống gói cập nhật...";

        try
        {
            var progress = new Progress<UpdateDownloadProgress>(p =>
            {
                DownloadProgressBar.Value = p.Percent;
                DownloadStatusText.Text = p.StatusText;
            });

            var pkgPath = await _updater.DownloadAndVerifyPackageAsync(info, progress, _cts.Token);

            var (launched, msg) = AutoUpdateService.LaunchUpdaterAndApply(
                pkgPath,
                () => Dispatcher.UIThread.Post(() =>
                {
                    _allowClose = true;
                    if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                        desktop.Shutdown(0);
                    else
                        Environment.Exit(0);
                }));

            DownloadStatusText.Foreground = launched
                ? new SolidColorBrush(Color.Parse("#1D4B32"))
                : new SolidColorBrush(Color.Parse("#BE123C"));
            DownloadStatusText.Text = msg;

            if (!launched)
            {
                _isDownloading = false;
                PrimaryBtn.IsEnabled = true;
            }
        }
        catch (OperationCanceledException)
        {
            _isDownloading = false;
            DownloadStatusText.Foreground = new SolidColorBrush(Color.Parse("#52525B"));
            DownloadStatusText.Text = "Đã hủy quá trình tải xuống.";
            PrimaryBtn.IsEnabled = true;
        }
        catch (Exception ex)
        {
            _isDownloading = false;
            DownloadStatusText.Foreground = new SolidColorBrush(Color.Parse("#BE123C"));
            DownloadStatusText.Text = $"LỖI: {ex.Message}";
            PrimaryBtn.IsEnabled = true;
        }
    }
}


using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public sealed record MeterQueueRoomOption(int Id, string Label);

public class MeterQueueItem : INotifyPropertyChanged
{
    private static readonly IBrush NormalConsumptionBrush = new SolidColorBrush(Color.Parse("#1F5A3D"));
    private static readonly IBrush WarnConsumptionBrush = new SolidColorBrush(Color.Parse("#EA580C"));
    private static readonly IBrush DangerConsumptionBrush = new SolidColorBrush(Color.Parse("#DC2626"));
    private static readonly IBrush NormalStatusBrush = new SolidColorBrush(Color.Parse("#52525B"));
    private static readonly IBrush SuccessStatusBrush = new SolidColorBrush(Color.Parse("#1F5A3D"));
    private static readonly IBrush WarnStatusBrush = new SolidColorBrush(Color.Parse("#B45309"));

    private bool _isSelected = true;
    private MeterQueueRoomOption? _selectedRoom;
    private int _previousReading;
    private string _currentReadingText = string.Empty;
    private string _statusText = "Đang chờ xử lý...";
    private string _statusTooltip = string.Empty;
    private bool _isWarning;
    private bool _isSuccess;
    private Bitmap? _thumbnail;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Action<MeterQueueItem, int>? OnRoomChanged { get; set; }
    public IReadOnlyList<MeterQueueRoomOption> RoomOptions { get; init; } = Array.Empty<MeterQueueRoomOption>();

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public int RoomId => SelectedRoom?.Id ?? 0;
    public string RoomName => SelectedRoom?.Label ?? "—";

    public MeterQueueRoomOption? SelectedRoom
    {
        get => _selectedRoom;
        set
        {
            if (!Equals(_selectedRoom, value))
            {
                _selectedRoom = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(RoomId));
                OnPropertyChanged(nameof(RoomName));
                if (value != null)
                    OnRoomChanged?.Invoke(this, value.Id);
            }
        }
    }

    public int PreviousReading
    {
        get => _previousReading;
        set
        {
            if (_previousReading != value)
            {
                _previousReading = value;
                OnPropertyChanged();
                NotifyConsumptionChanged();
            }
        }
    }

    public string CurrentReadingText
    {
        get => _currentReadingText;
        set
        {
            if (_currentReadingText != value)
            {
                _currentReadingText = value ?? string.Empty;
                OnPropertyChanged();
                NotifyConsumptionChanged();
            }
        }
    }

    public int CurrentReading => int.TryParse(_currentReadingText.Trim(), out int v) && v >= 0 ? v : -1;

    public bool HasValidReading => int.TryParse(_currentReadingText.Trim(), out int v) && v >= 0;

    public string Unit { get; init; } = "kWh";

    public int AnomalyThreshold => Unit == "m³" ? 30 : 170;

    public string ConsumptionText
    {
        get
        {
            if (!HasValidReading) return "Chờ nhập";
            if (CurrentReading < PreviousReading) return $"< kỳ trước";
            return $"{CurrentReading - PreviousReading} {Unit}";
        }
    }

    public IBrush ConsumptionBrush
    {
        get
        {
            if (!HasValidReading || CurrentReading < PreviousReading) return DangerConsumptionBrush;
            if ((CurrentReading - PreviousReading) > AnomalyThreshold) return WarnConsumptionBrush;
            return NormalConsumptionBrush;
        }
    }

    public string StatusText
    {
        get => _statusText;
        set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
    }

    public string StatusTooltip
    {
        get => string.IsNullOrWhiteSpace(_statusTooltip) ? _statusText : _statusTooltip;
        set { if (_statusTooltip != value) { _statusTooltip = value; OnPropertyChanged(); } }
    }

    public bool IsWarning
    {
        get => _isWarning;
        set { if (_isWarning != value) { _isWarning = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBrush)); } }
    }

    public bool IsSuccess
    {
        get => _isSuccess;
        set { if (_isSuccess != value) { _isSuccess = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBrush)); } }
    }

    public IBrush StatusBrush => IsWarning ? WarnStatusBrush : (IsSuccess ? SuccessStatusBrush : NormalStatusBrush);

    public string ImagePath { get; set; } = string.Empty;

    public Bitmap? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasThumbnail));
            OnPropertyChanged(nameof(NoThumbnail));
        }
    }

    public bool HasThumbnail => _thumbnail != null;
    public bool NoThumbnail => _thumbnail == null;

    private void NotifyConsumptionChanged()
    {
        OnPropertyChanged(nameof(CurrentReading));
        OnPropertyChanged(nameof(HasValidReading));
        OnPropertyChanged(nameof(ConsumptionText));
        OnPropertyChanged(nameof(ConsumptionBrush));
    }

    private void OnPropertyChanged([CallerMemberName] string? propName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}

public partial class MetersView : UserControl
{
    private static readonly HashSet<string> SupportedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".tif", ".tiff"
    };

    private readonly int _propertyId;
    private readonly ObservableCollection<MeterQueueItem> _queue = new();
    private string _selectedPeriod = "12/2026";
    private string _meterType = "Electric"; // Electric | Water
    private bool _isScanning;

    private bool IsWater => _meterType == "Water";
    private string CurrentUnit => IsWater ? "m³" : "kWh";
    private string CurrentMeterName => IsWater ? "đồng hồ nước" : "công-tơ điện";

    public MetersView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        QueueListControl.ItemsSource = _queue;
        PeriodCombo.SelectedIndex = 0;

        UploadZoneBtn.AddHandler(DragDrop.DragOverEvent, UploadZone_DragOver);
        UploadZoneBtn.AddHandler(DragDrop.DropEvent, UploadZone_Drop);

        UpdateMeterModeUi();
        RefreshQueueUi();
        LoadMeters();
    }

    private void SwitchToElectric_Click(object? sender, RoutedEventArgs e)
    {
        if (_meterType == "Electric") return;
        _meterType = "Electric";
        ClearQueueWithDispose();
        UpdateMeterModeUi();
        RefreshQueueUi();
        LoadMeters();
    }

    private void SwitchToWater_Click(object? sender, RoutedEventArgs e)
    {
        if (_meterType == "Water") return;
        _meterType = "Water";
        ClearQueueWithDispose();
        UpdateMeterModeUi();
        RefreshQueueUi();
        LoadMeters();
    }

    private void UpdateMeterModeUi()
    {
        TabElectricBtn.Classes.Set("active", !IsWater);
        TabWaterBtn.Classes.Set("active", IsWater);

        string periodText = (PeriodCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? $"Tháng {_selectedPeriod}";
        if (IsWater)
        {
            MeterModeHint.Text = "Đang ghi chỉ số nước (m³) · hỗ trợ Offline CPU OCR & ảnh đối chứng";
            ScanTitleLabel.Text = "Scan đồng hồ nước (OCR)";
            MeterTagBadge.Background = new SolidColorBrush(Color.Parse("#0284C7"));
            MeterTagText.Foreground = Brushes.White;
            MeterTagText.Text = "W01";
            MeterDigit5.Background = new SolidColorBrush(Color.Parse("#DC2626"));
            MeterUnitGraphic.Text = "m³";
            UploadPromptTitle.Text = "Kéo thả hoặc bấm chọn ảnh đồng hồ nước";
            UploadPromptHint.Text = "Tự đọc số trên CPU (không cần GPU). Chụp rõ số đen m³, bỏ số đỏ lít.";
            EmptyQueueText.Text = "Kéo thả/tải ảnh đồng hồ nước hoặc bấm '＋ Nhập tay' để ghi chỉ số nước kỳ này.";
            TableTitleLabel.Text = $"Bảng chỉ số nước · {periodText}";
        }
        else
        {
            MeterModeHint.Text = "Đang ghi chỉ số điện (kWh) · hỗ trợ Offline CPU OCR & ảnh đối chứng";
            ScanTitleLabel.Text = "Scan công-tơ điện (OCR)";
            MeterTagBadge.Background = new SolidColorBrush(Color.Parse("#F2A829"));
            MeterTagText.Foreground = new SolidColorBrush(Color.Parse("#111613"));
            MeterTagText.Text = "A01";
            MeterDigit5.Background = new SolidColorBrush(Color.Parse("#18181B"));
            MeterUnitGraphic.Text = "kWh";
            UploadPromptTitle.Text = "Kéo thả hoặc bấm chọn ảnh công-tơ";
            UploadPromptHint.Text = "Tự đọc số trên CPU (không cần GPU). Nhãn phòng dán phía trên dãy số, bỏ ô đỏ cuối.";
            EmptyQueueText.Text = "Kéo thả/tải ảnh công-tơ hoặc bấm '＋ Nhập tay' để ghi chỉ số điện kỳ này.";
            TableTitleLabel.Text = $"Bảng chỉ số điện · {periodText}";
        }
    }

    private void PeriodCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (PeriodCombo.SelectedItem is ComboBoxItem item && item.Tag is string period)
        {
            _selectedPeriod = period;
            TableTitleLabel.Text = IsWater
                ? $"Bảng chỉ số nước · {item.Content}"
                : $"Bảng chỉ số điện · {item.Content}";
            LoadMeters();
        }
    }

    private void LoadMeters()
    {
        using var db = new AppDbContext();
        int totalRooms = db.Rooms.Count(r => r.PropertyId == _propertyId);
        var list = db.MeterReadings.Include(m => m.Room)
            .Where(m => m.PropertyId == _propertyId && m.Period == _selectedPeriod && m.MeterType == _meterType)
            .OrderBy(m => m.Room!.Name)
            .ToList();

        RecordedCountLabel.Text = $"{list.Count}/{totalRooms} phòng đã ghi";

        MetersGrid.ItemsSource = list.Select((m, idx) =>
        {
            Bitmap? thumb = LoadThumbnailSafe(m.ImagePath);
            bool hasPhoto = thumb != null;
            return new
            {
                Index = idx + 1,
                m.Id,
                RoomName = $"P.{m.Room?.Name}",
                m.PreviousReading,
                m.CurrentReading,
                ConsumptionLabel = $"{m.Consumption} {CurrentUnit}",
                Thumbnail = thumb,
                HasPhoto = hasPhoto,
                NoPhoto = !hasPhoto,
                WarningNote = string.IsNullOrEmpty(m.WarningNote) ? "—" : m.WarningNote
            };
        }).ToList();
    }

    private static Bitmap? LoadThumbnailSafe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            using var fs = File.OpenRead(path);
            return Bitmap.DecodeToWidth(fs, 120);
        }
        catch
        {
            return null;
        }
    }

    private async void ViewPhoto_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int meterId) return;
        using var db = new AppDbContext();
        var m = db.MeterReadings.Include(x => x.Room).FirstOrDefault(x => x.Id == meterId);
        if (m == null || string.IsNullOrWhiteSpace(m.ImagePath) || !File.Exists(m.ImagePath)) return;

        string unit = m.MeterType == "Water" ? "m³" : "kWh";
        string label = m.MeterType == "Water" ? "đồng hồ nước" : "công-tơ điện";
        await ShowPhotoPreviewDialogAsync(
            title: $"Ảnh đối chứng {label} — P.{m.Room?.Name} · Kỳ {m.Period}",
            headerTitle: $"Phòng P.{m.Room?.Name} · Kỳ {m.Period}",
            headerSub: $"Kỳ trước: {m.PreviousReading}  →  Kỳ này: {m.CurrentReading}  ·  Ghi lúc: {m.RecordedAt:HH:mm dd/MM/yyyy}",
            badgeText: $"Tiêu thụ: {m.Consumption} {unit}",
            imagePath: m.ImagePath);
    }

    private async void PreviewQueuePhoto_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not MeterQueueItem item) return;
        if (string.IsNullOrWhiteSpace(item.ImagePath) || !File.Exists(item.ImagePath)) return;

        await ShowPhotoPreviewDialogAsync(
            title: $"Xem nhanh ảnh công-tơ — {item.RoomName}",
            headerTitle: $"{item.RoomName} · Kỳ {_selectedPeriod}",
            headerSub: $"Kỳ trước: {item.PreviousReading} {item.Unit}  ·  {item.StatusText}",
            badgeText: item.HasValidReading ? $"Tiêu thụ: {item.ConsumptionText}" : "Chờ nhập số",
            imagePath: item.ImagePath);
    }

    private async Task ShowPhotoPreviewDialogAsync(string title, string headerTitle, string headerSub, string badgeText, string imagePath)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        Bitmap? fullImg;
        try
        {
            using var fs = File.OpenRead(imagePath);
            fullImg = new Bitmap(fs);
        }
        catch
        {
            return;
        }

        var dlg = new Window
        {
            Title = title,
            Width = 680,
            Height = 580,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White
        };

        var dock = new DockPanel { Margin = new Thickness(18) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var badge = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#FFF7ED")),
            BorderBrush = new SolidColorBrush(Color.Parse("#FDBA74")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(10, 4),
            Child = new TextBlock
            {
                Text = badgeText,
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#EA580C"))
            }
        };
        DockPanel.SetDock(badge, Dock.Right);
        header.Children.Add(badge);
        header.Children.Add(new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = headerTitle, FontSize = 16, FontWeight = FontWeight.Bold },
                new TextBlock { Text = headerSub, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#71717A")) }
            }
        });
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);

        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var closeBtn = new Button { Content = "Đóng", Padding = new Thickness(18, 7), HorizontalAlignment = HorizontalAlignment.Right };
        closeBtn.Click += (_, _) => dlg.Close();
        DockPanel.SetDock(closeBtn, Dock.Right);
        footer.Children.Add(closeBtn);
        footer.Children.Add(new TextBlock
        {
            Text = Path.GetFileName(imagePath),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.Parse("#71717A")),
            VerticalAlignment = VerticalAlignment.Center
        });
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);

        dock.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#18181B")),
            CornerRadius = new CornerRadius(6),
            ClipToBounds = true,
            Child = new Image { Source = fullImg, Stretch = Stretch.Uniform }
        });

        dlg.Content = dock;
        await dlg.ShowDialog(owner);
        fullImg.Dispose();
    }

    private void RefreshQueueUi()
    {
        EmptyQueuePlaceholder.IsVisible = _queue.Count == 0;
        QueueCountLabel.Text = _isScanning
            ? "đang quét OCR..."
            : (_queue.Count == 0 ? "chưa có ảnh" : $"{_queue.Count} ảnh trong hàng đợi");
        QuotaLabel.Text = MeterOcrService.GetModeSummary();
    }

    private void UploadZone_DragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void UploadZone_Drop(object? sender, DragEventArgs e)
    {
        if (_isScanning || !e.Data.Contains(DataFormats.Files)) return;
        var items = e.Data.GetFiles();
        if (items == null) return;

        var paths = items
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p) && SupportedImageExtensions.Contains(Path.GetExtension(p!)))
            .Cast<string>()
            .ToList();

        if (paths.Count > 0)
            await ProcessPickedImagePathsAsync(paths);
    }

    private async void PickImages_Click(object? sender, RoutedEventArgs e)
    {
        if (_isScanning) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Chọn ảnh {CurrentMeterName}",
            AllowMultiple = true,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll }
        });

        if (files.Count == 0) return;

        var paths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
            .Cast<string>()
            .ToList();

        if (paths.Count > 0)
            await ProcessPickedImagePathsAsync(paths);
    }

    private async Task ProcessPickedImagePathsAsync(IReadOnlyList<string> paths)
    {
        List<Room> rooms;
        Dictionary<int, int> latestByRoom;
        using (var db = new AppDbContext())
        {
            rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).OrderBy(r => r.Name).ToList();
            if (rooms.Count == 0)
            {
                ShowFeedback("Cơ sở hiện chưa có phòng nào để gán chỉ số.", isError: true);
                return;
            }

            latestByRoom = db.MeterReadings
                .Where(m => m.PropertyId == _propertyId && m.MeterType == _meterType)
                .ToList()
                .GroupBy(m => m.RoomId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(x => x.RecordedAt).ThenByDescending(x => x.Id).First().CurrentReading);
        }

        var roomOptions = rooms.Select(r => new MeterQueueRoomOption(r.Id, $"P.{r.Name}")).ToList();
        var newItems = new List<MeterQueueItem>();
        int startIndex = _queue.Count;

        for (int i = 0; i < paths.Count; i++)
        {
            var fallbackRoom = roomOptions[(startIndex + i) % roomOptions.Count];
            int prev = latestByRoom.TryGetValue(fallbackRoom.Id, out int p) ? p : 0;
            var item = new MeterQueueItem
            {
                IsSelected = true,
                RoomOptions = roomOptions,
                SelectedRoom = fallbackRoom,
                PreviousReading = prev,
                CurrentReadingText = "",
                Unit = CurrentUnit,
                StatusText = "Đang chạy OCR nhận diện số...",
                ImagePath = paths[i],
                Thumbnail = LoadThumbnailSafe(paths[i]),
                OnRoomChanged = (row, newRoomId) =>
                {
                    row.PreviousReading = GetLatestReadingForRoom(newRoomId);
                }
            };
            newItems.Add(item);
            _queue.Add(item);
        }

        _isScanning = true;
        PickImagesBtn.IsEnabled = false;
        RefreshQueueUi();
        ShowFeedback($"Đang quét OCR {paths.Count} ảnh ({MeterOcrService.GetModeSummary()})...", isError: false);

        try
        {
            var results = await MeterOcrService.ScanBatchAsync(paths, rooms, latestByRoom, _meterType);
            int recognizedCount = 0;
            for (int i = 0; i < newItems.Count && i < results.Count; i++)
            {
                var item = newItems[i];
                var scan = results[i];

                if (scan.MatchedRoomId.HasValue)
                {
                    var matchedOpt = roomOptions.FirstOrDefault(o => o.Id == scan.MatchedRoomId.Value);
                    if (matchedOpt != null)
                    {
                        item.SelectedRoom = matchedOpt;
                        item.PreviousReading = latestByRoom.TryGetValue(matchedOpt.Id, out int rp) ? rp : 0;
                    }
                }

                if (scan.SuggestedReading.HasValue)
                {
                    item.CurrentReadingText = scan.SuggestedReading.Value.ToString();
                    recognizedCount++;
                }

                string roomHint = !string.IsNullOrWhiteSpace(scan.DetectedRoomCode)
                    ? $"[Khớp {scan.DetectedRoomCode}] "
                    : "";
                item.IsWarning = scan.IsWarning;
                item.IsSuccess = scan.Success && !scan.IsWarning;
                item.StatusText = roomHint + scan.Note;
                item.StatusTooltip = string.IsNullOrWhiteSpace(scan.RawText)
                    ? scan.Note
                    : $"{scan.EngineUsed}\nVăn bản OCR thô: {scan.RawText.Trim()}";
            }

            ShowFeedback($"Đã quét xong {paths.Count} ảnh: đọc tự động {recognizedCount}/{paths.Count} ảnh. Vui lòng kiểm tra trước khi lưu.", isError: false);
        }
        catch (Exception ex)
        {
            foreach (var item in newItems)
            {
                item.IsWarning = true;
                item.StatusText = "Lỗi OCR — vui lòng nhập tay";
                item.StatusTooltip = ex.Message;
            }
            ShowFeedback($"Lỗi quét OCR: {ex.Message}", isError: true);
        }
        finally
        {
            _isScanning = false;
            PickImagesBtn.IsEnabled = true;
            RefreshQueueUi();
        }
    }

    private int GetLatestReadingForRoom(int roomId)
    {
        using var db = new AppDbContext();
        return db.MeterReadings
            .Where(m => m.PropertyId == _propertyId && m.RoomId == roomId && m.MeterType == _meterType)
            .OrderByDescending(m => m.RecordedAt)
            .ThenByDescending(m => m.Id)
            .Select(m => m.CurrentReading)
            .FirstOrDefault();
    }

    private async void RescanQueue_Click(object? sender, RoutedEventArgs e)
    {
        if (_isScanning || _queue.Count == 0) return;

        List<Room> rooms;
        Dictionary<int, int> latestByRoom;
        using (var db = new AppDbContext())
        {
            rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).OrderBy(r => r.Name).ToList();
            latestByRoom = db.MeterReadings
                .Where(m => m.PropertyId == _propertyId && m.MeterType == _meterType)
                .ToList()
                .GroupBy(m => m.RoomId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(x => x.RecordedAt).ThenByDescending(x => x.Id).First().CurrentReading);
        }

        _isScanning = true;
        PickImagesBtn.IsEnabled = false;
        RefreshQueueUi();

        try
        {
            var snapshot = _queue.ToList();
            var paths = snapshot.Select(x => x.ImagePath).ToList();
            var results = await MeterOcrService.ScanBatchAsync(paths, rooms, latestByRoom, _meterType);
            int ok = 0;
            for (int i = 0; i < snapshot.Count && i < results.Count; i++)
            {
                var item = snapshot[i];
                var scan = results[i];
                if (scan.SuggestedReading.HasValue)
                {
                    item.CurrentReadingText = scan.SuggestedReading.Value.ToString();
                    ok++;
                }
                item.IsWarning = scan.IsWarning;
                item.IsSuccess = scan.Success && !scan.IsWarning;
                item.StatusText = scan.Note;
                item.StatusTooltip = string.IsNullOrWhiteSpace(scan.RawText) ? scan.Note : $"{scan.EngineUsed}\n{scan.RawText.Trim()}";
            }
            ShowFeedback($"Đã quét lại {_queue.Count} ảnh: đọc được {ok}/{_queue.Count} ảnh.", isError: false);
        }
        finally
        {
            _isScanning = false;
            PickImagesBtn.IsEnabled = true;
            RefreshQueueUi();
        }
    }

    private async void OpenOcrConfig_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var cfg = MeterOcrService.LoadConfig();
        var dlg = new Window
        {
            Title = "Cấu hình quét chỉ số công-tơ (Không cần GPU)",
            Width = 540,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White
        };

        var modeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        modeCombo.Items.Add(new ComboBoxItem { Content = "Offline CPU OCR (Windows built-in — Mặc định, 0đ, không cần mạng)", Tag = MeterOcrMode.OfflineCpu });
        modeCombo.Items.Add(new ComboBoxItem { Content = "Kết hợp: Cloud Vision AI ưu tiên, mất mạng tự lùi về Offline CPU", Tag = MeterOcrMode.AutoCloudWithOfflineFallback });
        modeCombo.Items.Add(new ComboBoxItem { Content = "Chỉ Cloud Vision AI (Gemini / OpenAI Compatible)", Tag = MeterOcrMode.CloudVision });
        modeCombo.SelectedIndex = cfg.Mode switch
        {
            MeterOcrMode.CloudVision => 2,
            MeterOcrMode.AutoCloudWithOfflineFallback => 1,
            _ => 0
        };

        var providerCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        providerCombo.Items.Add(new ComboBoxItem { Content = "Google Gemini Vision (Có gói miễn phí Google AI Studio)", Tag = "Gemini" });
        providerCombo.Items.Add(new ComboBoxItem { Content = "OpenAI / OpenRouter / Ollama Compatible", Tag = "OpenAICompatible" });
        providerCombo.SelectedIndex = cfg.CloudProvider == "OpenAICompatible" ? 1 : 0;

        var apiKeyBox = new TextBox { Text = cfg.ApiKey, PasswordChar = '●', Watermark = "Để trống nếu chỉ dùng Offline CPU OCR..." };
        var modelBox = new TextBox { Text = string.IsNullOrWhiteSpace(cfg.ModelName) ? "gemini-2.5-flash" : cfg.ModelName };
        var endpointBox = new TextBox { Text = string.IsNullOrWhiteSpace(cfg.CustomEndpoint) ? "https://api.openai.com/v1/chat/completions" : cfg.CustomEndpoint };
        var cloudPanel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Nhà cung cấp Cloud AI (tuỳ chọn, không tốn GPU máy trọ)", FontSize = 12, FontWeight = FontWeight.SemiBold },
                providerCombo,
                new Grid
                {
                    ColumnDefinitions = ColumnDefinitions.Parse("*,12,*"),
                    Children =
                    {
                        new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "API Key", FontSize = 12 }, apiKeyBox } }.WithGridCol(0),
                        new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Model", FontSize = 12 }, modelBox } }.WithGridCol(2)
                    }
                },
                new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Endpoint (chỉ dùng cho OpenAI Compatible)", FontSize = 12 }, endpointBox } }
            }
        };

        void SyncVisibility()
        {
            var selectedMode = (modeCombo.SelectedItem as ComboBoxItem)?.Tag is MeterOcrMode m ? m : MeterOcrMode.OfflineCpu;
            cloudPanel.IsVisible = selectedMode != MeterOcrMode.OfflineCpu;
        }
        modeCombo.SelectionChanged += (_, _) => SyncVisibility();
        SyncVisibility();

        var testMsg = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#1F5A3D")), IsVisible = false };
        var testBtn = new Button { Content = "Kiểm tra OCR ngay", Padding = new Thickness(12, 7) };
        var saveBtn = new Button { Content = "Lưu cấu hình", Classes = { "dark-pill" }, Padding = new Thickness(16, 7) };
        var cancelBtn = new Button { Content = "Đóng", Padding = new Thickness(12, 7) };

        void ApplyFormToCfg()
        {
            cfg.Mode = (modeCombo.SelectedItem as ComboBoxItem)?.Tag is MeterOcrMode m ? m : MeterOcrMode.OfflineCpu;
            cfg.CloudProvider = (providerCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Gemini";
            cfg.ApiKey = (apiKeyBox.Text ?? "").Trim();
            cfg.ModelName = string.IsNullOrWhiteSpace(modelBox.Text) ? "gemini-2.5-flash" : modelBox.Text.Trim();
            cfg.CustomEndpoint = string.IsNullOrWhiteSpace(endpointBox.Text) ? "https://api.openai.com/v1/chat/completions" : endpointBox.Text.Trim();
            MeterOcrService.SaveConfig(cfg);
        }

        testBtn.Click += async (_, _) =>
        {
            testBtn.IsEnabled = false;
            testMsg.Foreground = new SolidColorBrush(Color.Parse("#52525B"));
            testMsg.Text = "Đang chạy thử OCR trên ảnh mẫu...";
            testMsg.IsVisible = true;
            try
            {
                ApplyFormToCfg();
                var (ok, message) = await MeterOcrService.TestOcrSetupAsync();
                testMsg.Foreground = new SolidColorBrush(Color.Parse(ok ? "#1F5A3D" : "#B45309"));
                testMsg.Text = message;
            }
            finally
            {
                testBtn.IsEnabled = true;
            }
        };

        saveBtn.Click += (_, _) =>
        {
            ApplyFormToCfg();
            RefreshQueueUi();
            ShowFeedback($"Đã cập nhật cấu hình OCR: {MeterOcrService.GetModeSummary()}", isError: false);
            dlg.Close();
        };
        cancelBtn.Click += (_, _) => dlg.Close();

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Chọn cách đọc chỉ số đồng hồ (Không cần Card đồ họa)", FontSize = 15, FontWeight = FontWeight.Bold },
                new TextBlock
                {
                    Text = "Mặc định ứng dụng dùng Windows OCR tích hợp sẵn trên CPU. Nếu ảnh chụp bị chói đèn hoặc nghiêng khó đọc, có thể gắn thêm Gemini API Key (miễn phí tại aistudio.google.com).",
                    FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#71717A")), TextWrapping = TextWrapping.Wrap
                },
                new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Chế độ nhận diện", FontSize = 12, FontWeight = FontWeight.SemiBold }, modeCombo } },
                cloudPanel,
                testMsg,
                new DockPanel
                {
                    Margin = new Thickness(0, 6, 0, 0),
                    Children =
                    {
                        testBtn,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { cancelBtn, saveBtn }
                        }
                    }
                }
            }
        };

        await dlg.ShowDialog(owner);
        RefreshQueueUi();
    }

    private void ShowFeedback(string message, bool isError)
    {
        QueueFeedbackText.Text = message;
        QueueFeedbackText.Foreground = new SolidColorBrush(Color.Parse(isError ? "#DC2626" : "#1F5A3D"));
        QueueFeedbackText.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    private async void ManualEntry_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();

        var dlg = new Dialogs.ManualMeterDialog(rooms, null, _selectedPeriod, _meterType);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        var existing = db.MeterReadings.FirstOrDefault(m =>
            m.PropertyId == _propertyId && m.RoomId == dlg.SelectedRoomId && m.Period == _selectedPeriod && m.MeterType == _meterType);
        if (existing != null)
        {
            existing.PreviousReading = dlg.PreviousReading;
            existing.CurrentReading = dlg.CurrentReading;
            existing.WarningNote = dlg.WarningNote;
            if (!string.IsNullOrEmpty(dlg.ImagePath)) existing.ImagePath = dlg.ImagePath;
            existing.Status = "Đã lưu";
        }
        else
        {
            db.MeterReadings.Add(new MeterReading
            {
                PropertyId = _propertyId,
                RoomId = dlg.SelectedRoomId,
                Period = _selectedPeriod,
                MeterType = _meterType,
                PreviousReading = dlg.PreviousReading,
                CurrentReading = dlg.CurrentReading,
                WarningNote = dlg.WarningNote,
                ImagePath = dlg.ImagePath,
                Status = "Đã lưu"
            });
        }
        db.SaveChanges();
        LoadMeters();
    }

    private async void EditMeter_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var reading = db.MeterReadings.Include(m => m.Room).FirstOrDefault(m => m.Id == id);
        if (reading == null) return;
        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();

        var dlg = new Dialogs.ManualMeterDialog(rooms, reading);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        reading.PreviousReading = dlg.PreviousReading;
        reading.CurrentReading = dlg.CurrentReading;
        reading.WarningNote = dlg.WarningNote;
        if (!string.IsNullOrEmpty(dlg.ImagePath)) reading.ImagePath = dlg.ImagePath;
        reading.Status = "Đã lưu";
        db.SaveChanges();
        AuditService.Log("Chỉnh sửa chỉ số đồng hồ", $"P.{reading.Room?.Name} ({reading.Period})", $"Loại {reading.MeterType}: {reading.PreviousReading} → {reading.CurrentReading}", _propertyId);
        LoadMeters();
    }

    private void SelectAll_Changed(object? sender, RoutedEventArgs e)
    {
        bool check = SelectAllCheck.IsChecked == true;
        foreach (var item in _queue) item.IsSelected = check;
    }

    private void ClearQueue_Click(object? sender, RoutedEventArgs e)
    {
        ClearQueueWithDispose();
        QueueFeedbackText.IsVisible = false;
        RefreshQueueUi();
    }

    private void ClearQueueWithDispose()
    {
        foreach (var item in _queue)
        {
            item.Thumbnail?.Dispose();
            item.Thumbnail = null;
        }
        _queue.Clear();
    }

    private async void SaveSelected_Click(object? sender, RoutedEventArgs e)
    {
        var selected = _queue.Where(q => q.IsSelected).ToList();
        if (!selected.Any())
        {
            ShowFeedback("Chưa có dòng nào được chọn để lưu.", isError: true);
            return;
        }

        var invalidRows = selected.Where(x => x.RoomId == 0 || !x.HasValidReading).ToList();
        if (invalidRows.Count > 0)
        {
            ShowFeedback($"Còn {invalidRows.Count} dòng chưa nhập chỉ số hợp lệ (ví dụ {invalidRows[0].RoomName}). Vui lòng kiểm tra lại.", isError: true);
            return;
        }

        var lowerRows = selected.Where(x => x.CurrentReading < x.PreviousReading).ToList();
        if (lowerRows.Count > 0 && TopLevel.GetTopLevel(this) is Window owner)
        {
            var confirm = new ConfirmDialog(
                "Cảnh báo chỉ số thấp hơn kỳ trước",
                $"Có {lowerRows.Count} phòng ({string.Join(", ", lowerRows.Select(r => r.RoomName).Take(5))}) có chỉ số mới nhỏ hơn kỳ trước. Bạn có chắc muốn lưu (trường hợp thay đồng hồ mới)?",
                "Vẫn lưu");
            if (!await confirm.ShowDialog<bool>(owner))
                return;
        }

        using var db = new AppDbContext();
        int savedCount = 0;
        foreach (var item in selected)
        {
            string storedPhotoPath = MeterOcrService.CopyPhotoToEvidenceStorage(item.ImagePath);
            var existing = db.MeterReadings.FirstOrDefault(m =>
                m.PropertyId == _propertyId && m.RoomId == item.RoomId && m.Period == _selectedPeriod && m.MeterType == _meterType);

            int delta = Math.Max(0, item.CurrentReading - item.PreviousReading);
            int anomalyThreshold = IsWater ? 30 : 170;
            string warn = item.CurrentReading < item.PreviousReading
                ? $"Chỉ số mới ({item.CurrentReading}) < cũ ({item.PreviousReading})"
                : (delta > anomalyThreshold ? "Tiêu thụ cao bất thường" : "");

            if (existing != null)
            {
                existing.PreviousReading = item.PreviousReading;
                existing.CurrentReading = item.CurrentReading;
                existing.Status = "Đã lưu";
                existing.WarningNote = warn;
                if (!string.IsNullOrEmpty(storedPhotoPath)) existing.ImagePath = storedPhotoPath;
            }
            else
            {
                db.MeterReadings.Add(new MeterReading
                {
                    PropertyId = _propertyId,
                    RoomId = item.RoomId,
                    Period = _selectedPeriod,
                    MeterType = _meterType,
                    PreviousReading = item.PreviousReading,
                    CurrentReading = item.CurrentReading,
                    Status = "Đã lưu",
                    WarningNote = warn,
                    ImagePath = storedPhotoPath
                });
            }

            item.Thumbnail?.Dispose();
            item.Thumbnail = null;
            _queue.Remove(item);
            savedCount++;
        }

        db.SaveChanges();
        AuditService.Log("Lưu chỉ số đồng hồ hàng loạt", $"Kỳ {_selectedPeriod} ({_meterType})", $"Đã lưu {savedCount} phòng", _propertyId);
        RefreshQueueUi();
        LoadMeters();
        ShowFeedback($"✓ Đã lưu thành công {savedCount} chỉ số vào kỳ {_selectedPeriod}.", isError: false);
    }
}

internal static class MeterUiGridExtensions
{
    public static T WithGridCol<T>(this T control, int col) where T : Control
    {
        Grid.SetColumn(control, col);
        return control;
    }
}

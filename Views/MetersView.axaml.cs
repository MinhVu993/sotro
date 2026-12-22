using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public class MeterQueueItem
{
    public bool IsSelected { get; set; } = true;
    public int RoomId { get; set; }
    public string RoomName { get; set; } = string.Empty;
    public int PreviousReading { get; set; }
    public int CurrentReading { get; set; }
    public string Unit { get; set; } = "kWh";
    public string ConsumptionText => $"{Math.Max(0, CurrentReading - PreviousReading)} {Unit}";
    public string StatusText { get; set; } = "AI OCR · Sẵn sàng";
    public string ImagePath { get; set; } = string.Empty;
}

public partial class MetersView : UserControl
{
    private readonly int _propertyId;
    private readonly ObservableCollection<MeterQueueItem> _queue = new();
    private int _remainingQuota = 17;
    private string _selectedPeriod = "12/2026";
    private string _meterType = "Electric"; // Electric | Water

    private bool IsWater => _meterType == "Water";
    private string CurrentUnit => IsWater ? "m³" : "kWh";
    private string CurrentMeterName => IsWater ? "đồng hồ nước" : "công-tơ điện";

    public MetersView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        QueueListControl.ItemsSource = _queue;
        PeriodCombo.SelectedIndex = 0;
        UpdateMeterModeUi();
        RefreshQueueUi();
        LoadMeters();
    }

    private void SwitchToElectric_Click(object? sender, RoutedEventArgs e)
    {
        if (_meterType == "Electric") return;
        _meterType = "Electric";
        _queue.Clear();
        UpdateMeterModeUi();
        RefreshQueueUi();
        LoadMeters();
    }

    private void SwitchToWater_Click(object? sender, RoutedEventArgs e)
    {
        if (_meterType == "Water") return;
        _meterType = "Water";
        _queue.Clear();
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
            MeterModeHint.Text = "Đang ghi chỉ số nước (m³) · hỗ trợ AI OCR & ảnh đối chứng";
            ScanTitleLabel.Text = "Scan đồng hồ nước (AI)";
            MeterTagBadge.Background = new SolidColorBrush(Color.Parse("#0284C7"));
            MeterTagText.Foreground = Brushes.White;
            MeterTagText.Text = "W01";
            MeterDigit5.Background = new SolidColorBrush(Color.Parse("#DC2626"));
            MeterUnitGraphic.Text = "m³";
            UploadPromptTitle.Text = "Kéo thả hoặc bấm chọn ảnh đồng hồ nước";
            UploadPromptHint.Text = "Chụp rõ dãy số đen (m³) trên mặt đồng hồ nước, bỏ qua các số đỏ lít";
            EmptyQueueText.Text = "Tải ảnh đồng hồ nước hoặc bấm '＋ Nhập tay' để ghi chỉ số nước kỳ này.";
            TableTitleLabel.Text = $"Bảng chỉ số nước · {periodText}";
        }
        else
        {
            MeterModeHint.Text = "Đang ghi chỉ số điện (kWh) · hỗ trợ AI OCR & ảnh đối chứng";
            ScanTitleLabel.Text = "Scan công-tơ điện (AI)";
            MeterTagBadge.Background = new SolidColorBrush(Color.Parse("#F2A829"));
            MeterTagText.Foreground = new SolidColorBrush(Color.Parse("#111613"));
            MeterTagText.Text = "A01";
            MeterDigit5.Background = new SolidColorBrush(Color.Parse("#18181B"));
            MeterUnitGraphic.Text = "kWh";
            UploadPromptTitle.Text = "Kéo thả hoặc bấm chọn ảnh công-tơ";
            UploadPromptHint.Text = "Nhãn mã phòng dán phía trên dãy số, ô đỏ cuối không lấy";
            EmptyQueueText.Text = "Tải ảnh công-tơ hoặc bấm '＋ Nhập tay' để ghi chỉ số điện kỳ này.";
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
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        using var db = new AppDbContext();
        var m = db.MeterReadings.Include(x => x.Room).FirstOrDefault(x => x.Id == meterId);
        if (m == null || string.IsNullOrWhiteSpace(m.ImagePath) || !File.Exists(m.ImagePath)) return;

        Bitmap? fullImg;
        try
        {
            using var fs = File.OpenRead(m.ImagePath);
            fullImg = new Bitmap(fs);
        }
        catch
        {
            return;
        }

        string unit = m.MeterType == "Water" ? "m³" : "kWh";
        string label = m.MeterType == "Water" ? "đồng hồ nước" : "công-tơ điện";
        var dlg = new Window
        {
            Title = $"Ảnh đối chứng {label} — P.{m.Room?.Name} · Kỳ {m.Period}",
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
                Text = $"Tiêu thụ: {m.Consumption} {unit}",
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
                new TextBlock { Text = $"Phòng P.{m.Room?.Name} · Kỳ {m.Period}", FontSize = 16, FontWeight = FontWeight.Bold },
                new TextBlock
                {
                    Text = $"Kỳ trước: {m.PreviousReading}  →  Kỳ này: {m.CurrentReading}  ·  Ghi lúc: {m.RecordedAt:HH:mm dd/MM/yyyy}",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.Parse("#71717A"))
                }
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
            Text = Path.GetFileName(m.ImagePath),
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
        QueueCountLabel.Text = _queue.Count == 0 ? "chưa có ảnh" : $"{_queue.Count} ảnh trong hàng đợi";
        QuotaLabel.Text = $"dùng thử · còn {Math.Max(0, _remainingQuota)}/20 ảnh scan hôm nay";
    }

    private async void PickImages_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Chọn ảnh {CurrentMeterName}",
            AllowMultiple = true,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll }
        });

        if (files.Count == 0) return;

        using var db = new AppDbContext();
        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).OrderBy(r => r.Name).ToList();

        for (int i = 0; i < files.Count; i++)
        {
            var room = rooms.Count > 0 ? rooms[i % rooms.Count] : null;
            if (room == null) break;
            var latest = db.MeterReadings
                .Where(m => m.RoomId == room.Id && m.MeterType == _meterType)
                .OrderByDescending(m => m.RecordedAt)
                .ThenByDescending(m => m.Id)
                .FirstOrDefault();
            int prev = latest?.CurrentReading ?? 0;

            _queue.Add(new MeterQueueItem
            {
                IsSelected = true,
                RoomId = room.Id,
                RoomName = $"P.{room.Name}",
                PreviousReading = prev,
                CurrentReading = prev,
                Unit = CurrentUnit,
                StatusText = $"Ảnh đối chứng ({files[i].Name}) — Chờ nhập số",
                ImagePath = files[i].TryGetLocalPath() ?? string.Empty
            });
            _remainingQuota--;
        }
        RefreshQueueUi();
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
        QueueListControl.ItemsSource = null;
        QueueListControl.ItemsSource = _queue;
    }

    private void ClearQueue_Click(object? sender, RoutedEventArgs e)
    {
        _queue.Clear();
        RefreshQueueUi();
    }

    private void SaveDraft_Click(object? sender, RoutedEventArgs e)
    {
        foreach (var item in _queue) item.StatusText = "Đã lưu tạm";
        QueueListControl.ItemsSource = null;
        QueueListControl.ItemsSource = _queue;
    }

    private void SaveSelected_Click(object? sender, RoutedEventArgs e)
    {
        var selected = _queue.Where(q => q.IsSelected).ToList();
        if (!selected.Any()) return;

        using var db = new AppDbContext();
        foreach (var item in selected)
        {
            var existing = db.MeterReadings.FirstOrDefault(m =>
                m.PropertyId == _propertyId && m.RoomId == item.RoomId && m.Period == _selectedPeriod && m.MeterType == _meterType);
            int delta = Math.Max(0, item.CurrentReading - item.PreviousReading);
            int anomalyThreshold = IsWater ? 30 : 170;
            string warn = delta > anomalyThreshold ? "Tiêu thụ cao bất thường" : "";

            if (existing != null)
            {
                existing.PreviousReading = item.PreviousReading;
                existing.CurrentReading = item.CurrentReading;
                existing.Status = "Đã lưu";
                existing.WarningNote = warn;
                if (!string.IsNullOrEmpty(item.ImagePath)) existing.ImagePath = item.ImagePath;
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
                    ImagePath = item.ImagePath
                });
            }
            _queue.Remove(item);
        }
        db.SaveChanges();
        RefreshQueueUi();
        LoadMeters();
    }
}

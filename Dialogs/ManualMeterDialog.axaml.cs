using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class ManualMeterDialog : Window
{
    public record RoomItem(int Id, string Label);
    private readonly string _period;
    private readonly string _meterType;
    private readonly bool _isEditMode;

    private bool IsWater => _meterType == "Water";
    private string Unit => IsWater ? "m³" : "kWh";

    public int SelectedRoomId => (RoomCombo.SelectedItem as RoomItem)?.Id ?? 0;
    public int PreviousReading => int.TryParse(PrevBox.Text, out var v) && v >= 0 ? v : 0;
    public int CurrentReading => int.TryParse(CurrBox.Text, out var v) && v >= 0 ? v : 0;
    public string WarningNote => (NoteBox.Text ?? "").Trim();
    public string ImagePath { get; private set; } = string.Empty;

    public ManualMeterDialog(List<Room> rooms, MeterReading? existing = null, string period = "12/2026", string meterType = "Electric")
    {
        _period = period;
        _meterType = existing?.MeterType ?? meterType;
        _isEditMode = existing != null;
        InitializeComponent();
        var items = rooms.OrderBy(r => r.Name).Select(r => new RoomItem(r.Id, $"Phòng {r.Name}")).ToList();
        RoomCombo.ItemsSource = items;

        string meterLabel = IsWater ? "đồng hồ nước" : "công-tơ điện";
        Title = existing != null ? $"Cập nhật {meterLabel}" : $"Nhập tay chỉ số {meterLabel}";
        TitleText.Text = existing != null
            ? $"Cập nhật {meterLabel} · Phòng {existing.Room?.Name}"
            : $"Nhập tay chỉ số {meterLabel} · Kỳ {_period}";
        PrevLabel.Text = $"Chỉ số kỳ trước ({Unit})";
        CurrLabel.Text = $"Chỉ số kỳ này ({Unit})";
        ConsumptionLabel.Text = IsWater ? "Nước tiêu thụ kỳ này:" : "Điện tiêu thụ kỳ này:";
        PhotoLabel.Text = IsWater ? "Hình ảnh đồng hồ nước" : "Hình ảnh công-tơ điện";
        NoPhotoText.Text = IsWater
            ? "Chưa có ảnh đồng hồ nước (bấm 'Chọn / Đổi ảnh' để tải lên)"
            : "Chưa có ảnh công-tơ (bấm 'Chọn / Đổi ảnh' để tải lên)";

        if (existing != null)
        {
            int idx = items.FindIndex(i => i.Id == existing.RoomId);
            RoomCombo.SelectedIndex = idx >= 0 ? idx : 0;
            RoomCombo.IsEnabled = false;
            PrevBox.Text = existing.PreviousReading.ToString();
            CurrBox.Text = existing.CurrentReading.ToString();
            NoteBox.Text = existing.WarningNote;
            if (!string.IsNullOrEmpty(existing.ImagePath) && File.Exists(existing.ImagePath))
                SetPreviewImage(existing.ImagePath);
        }
        else if (items.Any())
        {
            RoomCombo.SelectedIndex = 0;
            AutoFillPreviousReading(items[0].Id);
        }

        UpdateConsumption();
    }

    private void RoomCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isEditMode) return;
        if (RoomCombo.SelectedItem is RoomItem item)
            AutoFillPreviousReading(item.Id);
    }

    private void AutoFillPreviousReading(int roomId)
    {
        using var db = new AppDbContext();
        var samePeriod = db.MeterReadings.FirstOrDefault(m => m.RoomId == roomId && m.Period == _period && m.MeterType == _meterType);
        if (samePeriod != null)
        {
            PrevBox.Text = samePeriod.PreviousReading.ToString();
            CurrBox.Text = samePeriod.CurrentReading.ToString();
            NoteBox.Text = samePeriod.WarningNote;
            UpdateConsumption();
            return;
        }

        var latest = db.MeterReadings
            .Where(m => m.RoomId == roomId && m.MeterType == _meterType)
            .OrderByDescending(m => m.RecordedAt)
            .ThenByDescending(m => m.Id)
            .FirstOrDefault();

        PrevBox.Text = latest != null ? latest.CurrentReading.ToString() : "0";
        CurrBox.Text = "";
        UpdateConsumption();
    }

    private void Reading_TextChanged(object? sender, TextChangedEventArgs e) => UpdateConsumption();

    private void UpdateConsumption()
    {
        if (string.IsNullOrWhiteSpace(CurrBox.Text))
        {
            ConsumptionText.Text = "—";
            return;
        }
        int diff = Math.Max(0, CurrentReading - PreviousReading);
        ConsumptionText.Text = $"{diff:N0} {Unit}";
    }

    private async void PickPhoto_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = IsWater ? "Chọn ảnh đồng hồ nước" : "Chọn ảnh công-tơ điện",
            AllowMultiple = false,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll }
        });
        if (files.Count == 0) return;

        var srcPath = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return;

        var destDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MeterPhotos");
        Directory.CreateDirectory(destDir);
        var destPath = Path.Combine(destDir, $"meter_{DateTime.Now:yyyyMMdd_HHmmss}{Path.GetExtension(srcPath)}");
        File.Copy(srcPath, destPath, true);

        SetPreviewImage(destPath);
    }

    private void SetPreviewImage(string path)
    {
        try
        {
            ImagePath = path;
            MeterImagePreview.Source = new Bitmap(path);
            MeterImagePreview.IsVisible = true;
            NoPhotoText.IsVisible = false;
        }
        catch { /* ignore invalid image */ }
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (SelectedRoomId == 0) return;
        if (string.IsNullOrWhiteSpace(CurrBox.Text) || !int.TryParse(CurrBox.Text, out _))
        {
            CurrBox.Focus();
            return;
        }
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}


using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SoTroLicenseManager;

public partial class MainWindow : Window
{
    private readonly string _privateKeyPath;
    private List<IssuedLicenseRecord> _records = new();
    private IssuedLicenseRecord? _lastIssued;

    public MainWindow()
    {
        InitializeComponent();
        _privateKeyPath = LicenseStore.FindDefaultPrivateKeyPath();
        PrivateKeyStatusText.Text = File.Exists(_privateKeyPath)
            ? $"✓ Khóa ký ECDSA P-256 sẵn sàng · Sổ lưu tại: {LicenseStore.LedgerPath}"
            : $"⚠ Không tìm thấy khóa riêng tư tại: {_privateKeyPath}";
        LoadGrid();
    }

    private void LoadGrid()
    {
        _records = LicenseStore.LoadLedger().OrderByDescending(r => r.IssuedAt).ToList();
        KpiSummaryText.Text = $"{_records.Count} key đã cấp · {_records.Sum(r => r.AmountVnd):N0}đ";
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        string kw = (SearchBox.Text ?? "").Trim().ToLowerInvariant();
        int statusIdx = StatusFilterCombo.SelectedIndex;

        var filtered = _records.Where(r =>
        {
            if (statusIdx == 1)
            {
                if (r.ExpiryDate.Year >= 2099) return false;
                int days = (int)(r.ExpiryDate.Date - DateTime.Today).TotalDays;
                if (days < 0 || days > 30) return false;
            }
            else if (statusIdx == 2)
            {
                if (r.ExpiryDate.Year >= 2099 || r.ExpiryDate.Date >= DateTime.Today) return false;
            }

            if (!string.IsNullOrEmpty(kw))
            {
                return r.CustomerName.ToLowerInvariant().Contains(kw) ||
                       r.Phone.Contains(kw) ||
                       r.HardwareId.ToLowerInvariant().Contains(kw) ||
                       r.LicenseKey.ToLowerInvariant().Contains(kw);
            }
            return true;
        }).Select(r => new
        {
            r.Id,
            r.CustomerName,
            Phone = string.IsNullOrEmpty(r.Phone) ? "—" : r.Phone,
            r.HardwareId,
            r.PlanCode,
            AmountStr = $"{r.AmountVnd:N0}đ",
            r.StatusLabel,
            r.LicenseKey
        }).ToList();

        var list = filtered.ToList();
        LicensesGrid.ItemsSource = list;
        LicensesGrid.IsVisible = list.Count > 0;
        EmptyStatePanel.IsVisible = list.Count == 0;
    }

    private void Search_Changed(object? sender, TextChangedEventArgs e) => ApplyFilters();
    private void Filter_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) ApplyFilters();
    }

    private void GenerateKey_Click(object? sender, RoutedEventArgs e)
    {
        FormErrorText.IsVisible = false;
        string customer = (CustomerBox.Text ?? "").Trim();
        string hwId = (HardwareIdBox.Text ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(customer) || string.IsNullOrWhiteSpace(hwId))
        {
            FormErrorText.Text = "Vui lòng nhập Tên khách hàng và Mã máy (Hardware ID).";
            FormErrorText.IsVisible = true;
            return;
        }

        string planTag = (PlanCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Lifetime";
        decimal.TryParse(AmountBox.Text, out decimal amount);

        try
        {
            var (key, code, planName, expiry) = LicenseStore.SignLicenseKey(_privateKeyPath, hwId, planTag);
            var rec = new IssuedLicenseRecord
            {
                CustomerName = customer,
                Phone = (PhoneBox.Text ?? "").Trim(),
                HardwareId = hwId,
                PlanCode = code,
                PlanName = planName,
                AmountVnd = Math.Max(0, amount),
                IssuedAt = DateTime.Now,
                ExpiryDate = expiry,
                LicenseKey = key,
                Note = (NoteBox.Text ?? "").Trim()
            };

            _records.Insert(0, rec);
            LicenseStore.SaveLedger(_records);
            _lastIssued = rec;

            GeneratedKeyBox.Text = key;
            ResultPanel.IsVisible = true;
            LoadGrid();
        }
        catch (Exception ex)
        {
            FormErrorText.Text = $"Lỗi tạo key: {ex.Message}";
            FormErrorText.IsVisible = true;
        }
    }

    private async void CopyKey_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard != null && !string.IsNullOrEmpty(GeneratedKeyBox.Text))
            await Clipboard.SetTextAsync(GeneratedKeyBox.Text);
    }

    private async void CopyZalo_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard == null || _lastIssued == null) return;
        string exp = _lastIssued.ExpiryDate.Year >= 2099 ? "Vĩnh viễn" : _lastIssued.ExpiryDate.ToString("dd/MM/yyyy");
        string msg =
            $"🔑 MÃ KÍCH HOẠT BẢN QUYỀN SỔ TRỌ\n" +
            $"Khách hàng: {_lastIssued.CustomerName}\n" +
            $"Gói: {_lastIssued.PlanName} (Hạn: {exp})\n" +
            $"Mã máy: {_lastIssued.HardwareId}\n" +
            $"------------------------\n" +
            $"{_lastIssued.LicenseKey}\n" +
            $"------------------------\n" +
            $"Hướng dẫn: Mở Sổ Trọ → góc dưới bên trái bấm 'Kích hoạt Bản quyền' → dán mã trên → bấm Kích hoạt.";
        await Clipboard.SetTextAsync(msg);
    }

    private async void RowCopyKey_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string key && Clipboard != null)
            await Clipboard.SetTextAsync(key);
    }

    private void ExportCsv_Click(object? sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Ma,KhachHang,SDT,HardwareId,Goi,SoTien,NgayCap,NgayHetHan,TrangThai,LicenseKey,GhiChu");
        foreach (var r in _records)
        {
            sb.AppendLine(string.Join(",",
                LicenseStore.CsvCell(r.Id),
                LicenseStore.CsvCell(r.CustomerName),
                LicenseStore.CsvCell(r.Phone),
                LicenseStore.CsvCell(r.HardwareId),
                LicenseStore.CsvCell(r.PlanCode),
                r.AmountVnd.ToString("0"),
                LicenseStore.CsvCell(r.IssuedAt.ToString("dd/MM/yyyy HH:mm")),
                LicenseStore.CsvCell(r.ExpiryDate.ToString("dd/MM/yyyy")),
                LicenseStore.CsvCell(r.StatusLabel),
                LicenseStore.CsvCell(r.LicenseKey),
                LicenseStore.CsvCell(r.Note)));
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"SoTro_Licenses_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}


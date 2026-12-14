using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using ZXing;
using ZXing.Windows.Compatibility;

namespace UniStayDesktop.Dialogs;

public partial class RoommatesDialog : Window
{
    private readonly int _tenantId;

    public RoommatesDialog(int tenantId)
    {
        _tenantId = tenantId;
        InitializeComponent();
        LoadRoommates();
    }

    private void LoadRoommates()
    {
        using var db = new AppDbContext();
        var tenant = db.Tenants.Find(_tenantId);
        var list = db.Roommates.Where(r => r.TenantId == _tenantId).ToList();

        if (tenant != null)
        {
            HeaderTitle.Text = $"Người ở chung phòng · {tenant.FullName}";
            HeaderSub.Text = $"Người đại diện: {tenant.FullName} + {list.Count} người ở chung (Tổng: {tenant.OccupantsCount} người)";
        }

        RoommatesGrid.ItemsSource = list.Select((r, idx) => new
        {
            Index = idx + 1,
            r.Id,
            r.FullName,
            Phone = string.IsNullOrEmpty(r.Phone) ? "—" : r.Phone,
            DobStr = r.DateOfBirth.HasValue ? r.DateOfBirth.Value.ToString("dd/MM/yyyy") : "—",
            Gender = string.IsNullOrEmpty(r.Gender) ? "—" : r.Gender,
            IdCardNumber = string.IsNullOrEmpty(r.IdCardNumber) ? "—" : r.IdCardNumber,
            OldIdCardNumber = string.IsNullOrEmpty(r.OldIdCardNumber) ? "—" : r.OldIdCardNumber,
            IssueDateStr = r.IdCardIssueDate.HasValue ? r.IdCardIssueDate.Value.ToString("dd/MM/yyyy") : "—",
            PermanentAddress = string.IsNullOrEmpty(r.PermanentAddress) ? "—" : r.PermanentAddress,
            r.Relationship
        }).ToList();
    }

    private async void ScanQrImage_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn ảnh chứa mã QR trên CCCD",
            AllowMultiple = false,
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll }
        });
        if (files.Count == 0) return;

        try
        {
            using var stream = await files[0].OpenReadAsync();
            using var bmp = new Bitmap(stream);
            var reader = new BarcodeReader { AutoRotate = true, Options = { TryHarder = true } };
            var result = reader.Decode(bmp);

            if (result != null && !string.IsNullOrWhiteSpace(result.Text))
            {
                QrRawInputBox.Text = result.Text;
                ApplyCccdQrString(result.Text);
            }
            else
            {
                ShowQrStatus("Không tìm thấy mã QR rõ nét trong ảnh.");
            }
        }
        catch (Exception ex)
        {
            ShowQrStatus($"Không thể đọc ảnh QR: {ex.Message}");
        }
    }

    private void TrySampleQr_Click(object? sender, RoutedEventArgs e)
    {
        const string sample = "079301025678|025998877|Trần Thảo Vy|20112001|Nữ|45 Lê Văn Việt, TP. Thủ Đức, TP.HCM|18062022";
        QrRawInputBox.Text = sample;
        ApplyCccdQrString(sample);
    }

    private void QrRawInputBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyCccdQrString(QrRawInputBox.Text ?? "");
            e.Handled = true;
        }
    }

    private void ParseQrInput_Click(object? sender, RoutedEventArgs e) => ApplyCccdQrString(QrRawInputBox.Text ?? "");

    private void ApplyCccdQrString(string raw)
    {
        var parts = raw.Trim().Split('|');
        if (parts.Length < 5)
        {
            ShowQrStatus("Chuỗi QR chưa đúng chuẩn CCCD Việt Nam.");
            return;
        }

        IdCardBox.Text = parts[0].Trim();
        OldIdCardBox.Text = parts[1].Trim();
        NameBox.Text = parts[2].Trim();

        if (DateTime.TryParseExact(parts[3].Trim(), "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dob))
            DobPicker.SelectedDate = dob;

        var g = parts[4].Trim().ToLowerInvariant();
        GenderCombo.SelectedIndex = g switch { "nam" => 1, "nữ" or "nu" => 2, _ => 3 };

        if (parts.Length > 5) AddressBox.Text = parts[5].Trim();
        if (parts.Length > 6 && DateTime.TryParseExact(parts[6].Trim(), "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iss))
            IssueDatePicker.SelectedDate = iss;

        ShowQrStatus($"✓ Đã điền tự động từ CCCD {parts[0]} · {parts[2]}");
    }

    private void ShowQrStatus(string msg)
    {
        QrStatusText.Text = msg;
        QrStatusText.IsVisible = true;
    }

    private void AddRoommate_Click(object? sender, RoutedEventArgs e)
    {
        var name = (NameBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            NameBox.Focus();
            return;
        }

        string gender = GenderCombo.SelectedIndex switch { 1 => "Nam", 2 => "Nữ", 3 => "Khác", _ => "" };

        using var db = new AppDbContext();
        db.Roommates.Add(new Roommate
        {
            TenantId = _tenantId,
            FullName = name,
            Phone = (PhoneBox.Text ?? "").Trim(),
            DateOfBirth = DobPicker.SelectedDate,
            Gender = gender,
            IdCardNumber = (IdCardBox.Text ?? "").Trim(),
            OldIdCardNumber = (OldIdCardBox.Text ?? "").Trim(),
            IdCardIssueDate = IssueDatePicker.SelectedDate,
            PermanentAddress = (AddressBox.Text ?? "").Trim(),
            Relationship = string.IsNullOrWhiteSpace(RelationBox.Text) ? "Bạn cùng phòng" : RelationBox.Text.Trim()
        });
        db.SaveChanges();

        var tenant = db.Tenants.Find(_tenantId);
        if (tenant != null)
        {
            tenant.OccupantsCount = 1 + db.Roommates.Count(r => r.TenantId == _tenantId);
            db.SaveChanges();
        }

        NameBox.Text = "";
        PhoneBox.Text = "";
        IdCardBox.Text = "";
        OldIdCardBox.Text = "";
        AddressBox.Text = "";
        QrRawInputBox.Text = "";
        DobPicker.SelectedDate = null;
        IssueDatePicker.SelectedDate = null;
        GenderCombo.SelectedIndex = 0;
        QrStatusText.IsVisible = false;

        LoadRoommates();
    }

    private async void DeleteRoommate_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var rm = db.Roommates.Find(id);
        if (rm == null) return;

        var confirm = new ConfirmDialog("Xoá người ở chung", $"Xoá {rm.FullName} khỏi danh sách người ở chung phòng này?");
        if (!await confirm.ShowDialog<bool>(this)) return;

        db.Roommates.Remove(rm);
        db.SaveChanges();

        var tenant = db.Tenants.Find(_tenantId);
        if (tenant != null)
        {
            tenant.OccupantsCount = 1 + db.Roommates.Count(r => r.TenantId == _tenantId);
            db.SaveChanges();
        }
        LoadRoommates();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}

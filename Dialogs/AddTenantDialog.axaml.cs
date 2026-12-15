using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using ZXing;
using ZXing.Windows.Compatibility;

namespace UniStayDesktop.Dialogs;

public partial class AddTenantDialog : Window
{
    public record RoomOption(int? Id, string Label);

    public string FullName => (FullNameBox.Text ?? "").Trim();
    public string IdCardNumber => (IdCardBox.Text ?? "").Trim();
    public string OldIdCardNumber => (OldIdCardBox.Text ?? "").Trim();
    public DateTime? IdCardIssueDate => IdIssueDatePicker.SelectedDate;
    public string PermanentAddress => (AddressBox.Text ?? "").Trim();
    public string Phone => (PhoneBox.Text ?? "").Trim();
    public DateTime? DateOfBirth => DobPicker.SelectedDate;
    public string Gender => GenderCombo.SelectedIndex switch { 1 => "Nam", 2 => "Nữ", 3 => "Khác", _ => "" };
    public string LicensePlates => (LicensePlatesBox.Text ?? "").Trim();
    public string EmergencyContact => (EmergencyBox.Text ?? "").Trim();
    public int OccupantsCount => int.TryParse(OccupantsBox.Text, out var v) && v > 0 ? v : 1;
    public int VehiclesCount => int.TryParse(VehiclesBox.Text, out var v) && v >= 0 ? v : 0;
    public DateTime MoveInDate => MoveInPicker.SelectedDate ?? DateTime.Today;
    public int? SelectedRoomId => (RoomCombo.SelectedItem as RoomOption)?.Id;
    public int? InitialElectricReading => int.TryParse(InitialMeterBox.Text, out var v) && v >= 0 ? v : null;
    public bool TemporaryResidenceRegistered => TempResCheck.IsChecked == true;
    public DateTime? TempResidenceExpiry => TempExpiryPicker.SelectedDate ?? (TemporaryResidenceRegistered ? DateTime.Today.AddYears(2) : null);

    public AddTenantDialog(List<Room> rooms, int? preselectedRoomId = null, Tenant? existing = null)
    {
        InitializeComponent();
        MoveInPicker.SelectedDate = DateTime.Today;

        var options = new List<RoomOption> { new(null, "— Chưa xếp phòng —") };
        var availableRooms = rooms
            .Where(r => r.Status == RoomStatus.Vacant
                     || (existing?.RoomId != null && r.Id == existing.RoomId.Value)
                     || (preselectedRoomId.HasValue && r.Id == preselectedRoomId.Value))
            .OrderBy(r => r.Name);
        options.AddRange(availableRooms.Select(r => new RoomOption(r.Id, $"Phòng {r.Name} ({r.StatusLabel})")));
        RoomCombo.ItemsSource = options;

        if (existing != null)
        {
            Title = $"Cập nhật khách thuê · {existing.FullName}";
            DialogTitleText.Text = $"Cập nhật khách thuê · {existing.FullName}";
            SubmitBtn.Content = "Lưu thay đổi";

            FullNameBox.Text = existing.FullName;
            IdCardBox.Text = existing.IdCardNumber;
            OldIdCardBox.Text = existing.OldIdCardNumber;
            IdIssueDatePicker.SelectedDate = existing.IdCardIssueDate;
            AddressBox.Text = existing.PermanentAddress;
            PhoneBox.Text = existing.Phone;
            DobPicker.SelectedDate = existing.DateOfBirth;
            GenderCombo.SelectedIndex = existing.Gender switch { "Nam" => 1, "Nữ" => 2, "Khác" => 3, _ => 0 };
            LicensePlatesBox.Text = existing.LicensePlates;
            EmergencyBox.Text = existing.EmergencyContact;
            OccupantsBox.Text = existing.OccupantsCount.ToString();
            VehiclesBox.Text = existing.VehiclesCount.ToString();
            MoveInPicker.SelectedDate = existing.MoveInDate;
            TempResCheck.IsChecked = existing.TemporaryResidenceRegistered;
            TempExpiryPicker.SelectedDate = existing.TempResidenceExpiry;
            InitialMeterBox.IsEnabled = false;

            int idx = existing.RoomId.HasValue ? options.FindIndex(o => o.Id == existing.RoomId.Value) : 0;
            RoomCombo.SelectedIndex = idx >= 0 ? idx : 0;
        }
        else
        {
            int idx = preselectedRoomId.HasValue ? options.FindIndex(o => o.Id == preselectedRoomId.Value) : 0;
            RoomCombo.SelectedIndex = idx >= 0 ? idx : 0;
        }

        Opened += (_, _) => FullNameBox.Focus();
    }

    private void BlacklistField_Changed(object? sender, TextChangedEventArgs e)
    {
        var hit = AuditService.CheckBlacklist(IdCardBox.Text, PhoneBox.Text);
        if (hit != null)
        {
            BlacklistAlertText.Text = $"CẢNH BÁO DANH SÁCH ĐEN ({hit.Severity}): {hit.FullName} — Lý do: {hit.Reason}";
            BlacklistAlertBanner.IsVisible = true;
        }
        else
        {
            BlacklistAlertBanner.IsVisible = false;
        }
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
                ShowQrStatus("Không tìm thấy mã QR rõ nét trong ảnh. Hãy chụp gần góc trên bên phải của CCCD.");
            }
        }
        catch (Exception ex)
        {
            ShowQrStatus($"Không thể đọc ảnh QR: {ex.Message}");
        }
    }

    private void TrySampleQr_Click(object? sender, RoutedEventArgs e)
    {
        const string sample = "079200018456|025123456|Nguyễn Hoàng Minh|15082000|Nam|128 Nguyễn Văn Cừ, Q.5, TP.HCM|12052022";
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
            ShowQrStatus("Chuỗi QR chưa đúng chuẩn CCCD Việt Nam (cần có dấu '|' ngăn cách các trường).");
            return;
        }

        IdCardBox.Text = parts[0].Trim();
        OldIdCardBox.Text = parts[1].Trim();
        FullNameBox.Text = parts[2].Trim();

        if (DateTime.TryParseExact(parts[3].Trim(), "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dob))
            DobPicker.SelectedDate = dob;

        var gender = parts[4].Trim().ToLowerInvariant();
        GenderCombo.SelectedIndex = gender switch
        {
            "nam" => 1,
            "nữ" or "nu" => 2,
            _ => 3
        };

        var addr = parts.Length > 5 ? parts[5].Trim() : "";
        AddressBox.Text = addr;

        if (parts.Length > 6 && DateTime.TryParseExact(parts[6].Trim(), "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var issueDate))
            IdIssueDatePicker.SelectedDate = issueDate;

        ShowQrStatus($"✓ Đã điền tự động từ CCCD {parts[0]} · {parts[2]}" + (string.IsNullOrEmpty(addr) ? "" : $" ({addr})"));
    }

    private void ShowQrStatus(string msg)
    {
        QrStatusText.Text = msg;
        QrStatusText.IsVisible = true;
    }

    private void Add_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FullName))
        {
            FullNameBox.Focus();
            return;
        }
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}

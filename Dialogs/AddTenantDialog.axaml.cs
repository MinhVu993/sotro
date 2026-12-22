using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using UniStayDesktop.Data;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using ZXing;
using ZXing.Windows.Compatibility;

namespace UniStayDesktop.Dialogs;

public partial class AddTenantDialog : Window
{
    private readonly int? _editingTenantId;
    private readonly int _propertyId;
    private SerialPort? _serialPort;
    private readonly StringBuilder _serialBuffer = new();
    private readonly object _serialLock = new();
    private Timer? _serialFlushTimer;
    private Timer? _comHotPlugTimer;
    private bool _userDisconnectedCom;

    private static string ScannerConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoTro",
        "scanner-com-port.txt");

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
        _editingTenantId = existing?.Id;
        _propertyId = existing?.PropertyId ?? rooms.FirstOrDefault()?.PropertyId ?? 0;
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

        Opened += (_, _) =>
        {
            LoadComPortsAndAutoConnect();
            _comHotPlugTimer = new Timer(_ => CheckComHotPlug(), null, 2000, 2000);
            FullNameBox.Focus();
        };
        Closed += (_, _) =>
        {
            _comHotPlugTimer?.Dispose();
            _comHotPlugTimer = null;
            CloseSerialPort();
        };
    }

    private void LoadComPortsAndAutoConnect()
    {
        var ports = SerialPort.GetPortNames().OrderBy(p => p).ToList();
        ComPortCombo.ItemsSource = ports;
        if (ports.Count == 0)
        {
            ComPortCombo.SelectedIndex = -1;
            ComConnectBtn.IsEnabled = false;
            return;
        }

        ComConnectBtn.IsEnabled = true;
        string savedPort = string.Empty;
        try
        {
            if (File.Exists(ScannerConfigPath))
                savedPort = File.ReadAllText(ScannerConfigPath).Trim();
        }
        catch { }

        int idx = !string.IsNullOrEmpty(savedPort) ? ports.IndexOf(savedPort) : -1;
        int targetIdx = idx >= 0 ? idx : 0;
        ComPortCombo.SelectedIndex = targetIdx;

        // Tự động kết nối ngay cổng đã lưu hoặc cổng COM đầu tiên tìm thấy
        if (!_userDisconnectedCom)
            OpenSerialPort(ports[targetIdx]);
    }

    private void CheckComHotPlug()
    {
        if (_userDisconnectedCom || (_serialPort is { IsOpen: true })) return;
        var ports = SerialPort.GetPortNames();
        if (ports.Length > 0)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (!_userDisconnectedCom && (_serialPort == null || !_serialPort.IsOpen))
                    LoadComPortsAndAutoConnect();
            });
        }
    }

    private void RefreshComPorts_Click(object? sender, RoutedEventArgs e)
    {
        CloseSerialPort();
        LoadComPortsAndAutoConnect();
        QrStatusText.Text = ComPortCombo.ItemsSource is System.Collections.ICollection c && c.Count > 0
            ? $"Đã tìm thấy {c.Count} cổng COM."
            : "Không tìm thấy cổng COM nào. Kiểm tra cáp/driver máy quét Zebra.";
        QrStatusText.IsVisible = true;
    }

    private void ToggleComPort_Click(object? sender, RoutedEventArgs e)
    {
        if (_serialPort is { IsOpen: true })
        {
            _userDisconnectedCom = true;
            CloseSerialPort();
            QrStatusText.Text = "Đã ngắt kết nối cổng COM.";
            QrStatusText.IsVisible = true;
            return;
        }

        _userDisconnectedCom = false;
        if (ComPortCombo.SelectedItem is string portName && !string.IsNullOrWhiteSpace(portName))
            OpenSerialPort(portName);
    }

    private void OpenSerialPort(string portName)
    {
        CloseSerialPort();
        try
        {
            var sp = new SerialPort(portName, 9600, Parity.None, 8, StopBits.One)
            {
                Encoding = Encoding.UTF8,
                DtrEnable = true,
                RtsEnable = true,
                ReadTimeout = 500
            };
            sp.DataReceived += SerialPort_DataReceived;
            sp.Open();
            _serialPort = sp;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScannerConfigPath)!);
                File.WriteAllText(ScannerConfigPath, portName);
            }
            catch { }

            ComConnectBtn.Content = $"Ngắt {portName}";
            QrStatusText.Text = $"✓ Đã kết nối máy quét cổng {portName} (9600, UTF-8). Hãy quét mã QR CCCD!";
            QrStatusText.IsVisible = true;
        }
        catch (Exception ex)
        {
            ComConnectBtn.Content = "Kết nối COM";
            QrStatusText.Text = $"Không mở được {portName}: {ex.Message}";
            QrStatusText.IsVisible = true;
        }
    }

    private void CloseSerialPort()
    {
        _serialFlushTimer?.Dispose();
        _serialFlushTimer = null;
        if (_serialPort != null)
        {
            try
            {
                _serialPort.DataReceived -= SerialPort_DataReceived;
                if (_serialPort.IsOpen) _serialPort.Close();
                _serialPort.Dispose();
            }
            catch { }
            _serialPort = null;
        }
        ComConnectBtn.Content = "Kết nối COM";
    }

    private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        if (sender is not SerialPort sp || !sp.IsOpen) return;
        try
        {
            string chunk = sp.ReadExisting();
            if (string.IsNullOrEmpty(chunk)) return;

            string? completePayload = null;
            lock (_serialLock)
            {
                _serialBuffer.Append(chunk);
                string current = _serialBuffer.ToString();
                int nlIdx = current.IndexOfAny(new[] { '\r', '\n' });
                if (nlIdx >= 0)
                {
                    completePayload = current[..nlIdx].Trim();
                    _serialBuffer.Clear();
                    _serialFlushTimer?.Dispose();
                    _serialFlushTimer = null;
                }
                else
                {
                    _serialFlushTimer?.Dispose();
                    _serialFlushTimer = new Timer(_ => FlushSerialBufferOnIdle(), null, 180, Timeout.Infinite);
                }
            }

            if (!string.IsNullOrWhiteSpace(completePayload))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    QrRawInputBox.Text = completePayload;
                    ApplyCccdQrString(completePayload);
                });
            }
        }
        catch { }
    }

    private void FlushSerialBufferOnIdle()
    {
        string? payload = null;
        lock (_serialLock)
        {
            if (_serialBuffer.Length > 0)
            {
                payload = _serialBuffer.ToString().Trim();
                _serialBuffer.Clear();
            }
        }
        if (!string.IsNullOrWhiteSpace(payload))
        {
            Dispatcher.UIThread.Post(() =>
            {
                QrRawInputBox.Text = payload;
                ApplyCccdQrString(payload);
            });
        }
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
            ShowQrStatus("Vui lòng nhập họ và tên khách thuê.");
            FullNameBox.Focus();
            return;
        }

        string cccd = IdCardNumber;
        if (!string.IsNullOrWhiteSpace(cccd) && _propertyId > 0)
        {
            using var db = new AppDbContext();
            var dup = db.Tenants.FirstOrDefault(t =>
                t.PropertyId == _propertyId &&
                !t.IsDeleted &&
                t.IdCardNumber == cccd &&
                (!_editingTenantId.HasValue || t.Id != _editingTenantId.Value));
            if (dup != null)
            {
                ShowQrStatus($"⚠️ Số CCCD {cccd} đã tồn tại ở hồ sơ khách '{dup.FullName}'. Vui lòng kiểm tra để tránh trùng lặp.");
                IdCardBox.Focus();
                return;
            }
        }

        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}

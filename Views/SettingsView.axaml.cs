using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class SettingsView : UserControl
{
    private readonly int _propertyId;
    private Button[] _tabButtons = Array.Empty<Button>();
    private Control[] _tabPanels = Array.Empty<Control>();

    public SettingsView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        _tabButtons = new[] { TabElectric, TabWater, TabMotel, TabBank, TabSmartMeter, TabHistory, TabAccount, TabUpdate };
        _tabPanels = new Control[] { PanelElectric, PanelWater, PanelMotel, PanelBank, PanelSmartMeter, PanelHistory, PanelAccount, PanelUpdate };
        LoadSettings();
        LoadOcrSettings();
        LoadPriceHistory();
        LoadUpdateSettings();
    }

    private void Tab_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button clicked) return;
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            bool active = _tabButtons[i] == clicked;
            _tabButtons[i].Classes.Set("active", active);
            _tabPanels[i].IsVisible = active;
        }
    }

    private void LoadSettings()
    {
        using var db = new AppDbContext();
        var p = db.Properties.Find(_propertyId);
        if (p == null) return;

        ElectricHeaderTitle.Text = $"Giá điện · {p.Name}";
        ElectricModeCombo.SelectedIndex = p.ElectricPricingMode.Contains("Bậc thang") ? 1 : 0;
        ElectricPriceBox.Text = p.ElectricUnitPrice.ToString("0");
        WaterModeCombo.SelectedIndex = p.WaterPricingMode.Contains("m³") ? 1 : 0;
        WaterM3PriceBox.Text = p.WaterPricePerM3.ToString("0");
        WaterPriceBox.Text = p.WaterUnitPrice.ToString("0");
        WifiPriceBox.Text = p.WifiFee.ToString("0");
        TrashPriceBox.Text = p.TrashFee.ToString("0");
        ParkingPriceBox.Text = p.ParkingFeePerVehicle.ToString("0");
        FirstHoursCountBox.Text = p.FirstHoursCount.ToString();
        FirstHoursPriceBox.Text = p.FirstHoursPrice.ToString("0");
        ExtraHourPriceBox.Text = p.ExtraHourPrice.ToString("0");
        RoundingMinutesBox.Text = p.RoundingMinutes.ToString();
        OvernightPriceBox.Text = p.OvernightPrice.ToString("0");
        DailyPriceBox.Text = p.DailyPrice.ToString("0");
        UpdateMotelPreview();
        BankNameBox.Text = p.BankName;
        BankAccBox.Text = p.BankAccountNumber;
        BankHolderBox.Text = p.BankAccountHolder;
        PropNameBox.Text = p.Name;
        PropAddressBox.Text = p.Address;
        var ownerStaff = db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault(s => s.Role == "Chủ nhà" || s.Role == "Quản lý")
                         ?? db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
        OwnerPhoneBox.Text = ownerStaff?.Phone ?? string.Empty;

        var bkCfg = AutoBackupService.LoadConfig();
        AutoBackupEnableCheck.IsChecked = bkCfg.Enabled;
        AutoBackupFolderBox.Text = bkCfg.BackupFolder;
        AutoBackupLastInfoText.Text = bkCfg.LastBackupAt.HasValue
            ? $"Bản sao tự động gần nhất: {bkCfg.LastBackupAt.Value:HH:mm dd/MM/yyyy} · Giữ tối đa {bkCfg.MaxRetainedFiles} bản"
            : $"Chưa có bản sao tự động · Sẽ lưu vào thư mục trên mỗi khi thoát phần mềm";
        int schemaVer = DatabaseMigrator.GetSchemaVersion(AppDbContext.DbPath);
        string encBadge = DatabaseSecurityService.IsEncryptedAndReadable(AppDbContext.DbPath, out _)
            ? "Mã hóa AES-256"
            : "Chưa mã hóa";
        DbPathInfoText.Text = $"CSDL hiện tại ({encBadge} · Schema v{schemaVer}): {AppDbContext.DbPath}";
    }

    private void OpenDataFolder_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            string? dir = Path.GetDirectoryName(AppDbContext.DbPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch { }
    }

    private async void PickAutoBackupFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Chọn thư mục lưu Auto-Backup (Google Drive / OneDrive / USB)",
            AllowMultiple = false
        });
        if (folders.Count > 0)
        {
            var local = folders[0].TryGetLocalPath();
            if (!string.IsNullOrEmpty(local))
                AutoBackupFolderBox.Text = local;
        }
    }

    private void SaveAndRunAutoBackup_Click(object? sender, RoutedEventArgs e)
    {
        var cfg = AutoBackupService.LoadConfig();
        cfg.Enabled = AutoBackupEnableCheck.IsChecked == true;
        if (!string.IsNullOrWhiteSpace(AutoBackupFolderBox.Text))
            cfg.BackupFolder = AutoBackupFolderBox.Text.Trim();
        AutoBackupService.SaveConfig(cfg);

        if (AutoBackupService.RunBackupNow(out string savedPath, out string err))
        {
            AutoBackupLastInfoText.Text = $"Đã sao lưu tự động lúc {DateTime.Now:HH:mm dd/MM/yyyy} → {savedPath}";
            SavedAccountMsg.Text = $"Đã lưu cấu hình Auto-Backup & tạo bản dự phòng thành công: {Path.GetFileName(savedPath)}";
            SavedAccountMsg.IsVisible = true;
            AuditService.Log("Sao lưu CSDL tự động", Path.GetFileName(savedPath), $"Thư mục: {cfg.BackupFolder}", _propertyId);
        }
        else
        {
            SavedAccountMsg.Text = $"Lỗi Auto-Backup: {err}";
            SavedAccountMsg.IsVisible = true;
        }
    }

    private async void OpenLicense_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new LicenseDialog();
        await dlg.ShowDialog<bool>(owner);
    }

    private void SaveElectric_Click(object? sender, RoutedEventArgs e)
    {
        using var db = new AppDbContext();
        var p = db.Properties.Find(_propertyId);
        if (p == null) return;

        string newMode = ElectricModeCombo.SelectedIndex == 1 ? "Bậc thang EVN (6 bậc)" : "Đơn giá cố định";
        if (p.ElectricPricingMode != newMode)
        {
            LogPriceChange(db, "Cách tính điện", p.ElectricPricingMode, newMode);
            p.ElectricPricingMode = newMode;
        }
        if (decimal.TryParse(ElectricPriceBox.Text, out var elec) && p.ElectricUnitPrice != elec)
        {
            LogPriceChange(db, "Giá điện (đ/kWh)", $"{p.ElectricUnitPrice:N0}đ", $"{elec:N0}đ");
            p.ElectricUnitPrice = elec;
        }
        db.SaveChanges();
        LoadPriceHistory();
        SavedElectricMsg.IsVisible = true;
    }

    private void SaveWater_Click(object? sender, RoutedEventArgs e)
    {
        using var db = new AppDbContext();
        var p = db.Properties.Find(_propertyId);
        if (p == null) return;

        string newWaterMode = WaterModeCombo.SelectedIndex == 1 ? "Theo đồng hồ (m³)" : "Khoán theo người";
        if (p.WaterPricingMode != newWaterMode)
        {
            LogPriceChange(db, "Cách tính nước", p.WaterPricingMode, newWaterMode);
            p.WaterPricingMode = newWaterMode;
        }
        if (decimal.TryParse(WaterM3PriceBox.Text, out var wm3) && p.WaterPricePerM3 != wm3)
        {
            LogPriceChange(db, "Giá nước (đ/m³)", $"{p.WaterPricePerM3:N0}đ", $"{wm3:N0}đ");
            p.WaterPricePerM3 = wm3;
        }
        if (decimal.TryParse(WaterPriceBox.Text, out var water) && p.WaterUnitPrice != water)
        {
            LogPriceChange(db, "Nước khoán/người", $"{p.WaterUnitPrice:N0}đ", $"{water:N0}đ");
            p.WaterUnitPrice = water;
        }
        if (decimal.TryParse(WifiPriceBox.Text, out var wifi) && p.WifiFee != wifi)
        {
            LogPriceChange(db, "Phí Wifi/tháng", $"{p.WifiFee:N0}đ", $"{wifi:N0}đ");
            p.WifiFee = wifi;
        }
        if (decimal.TryParse(TrashPriceBox.Text, out var trash) && p.TrashFee != trash)
        {
            LogPriceChange(db, "Phí rác/tháng", $"{p.TrashFee:N0}đ", $"{trash:N0}đ");
            p.TrashFee = trash;
        }
        if (decimal.TryParse(ParkingPriceBox.Text, out var parking) && p.ParkingFeePerVehicle != parking)
        {
            LogPriceChange(db, "Phí gửi xe/tháng", $"{p.ParkingFeePerVehicle:N0}đ", $"{parking:N0}đ");
            p.ParkingFeePerVehicle = parking;
        }
        db.SaveChanges();
        LoadPriceHistory();
        SavedWaterMsg.IsVisible = true;
    }

    private void LogPriceChange(AppDbContext db, string item, string oldVal, string newVal)
    {
        db.PriceHistories.Add(new PriceHistory
        {
            PropertyId = _propertyId,
            ItemName = item,
            OldValue = oldVal,
            NewValue = newVal,
            ChangedAt = DateTime.Now,
            Note = "Cập nhật từ Cài đặt"
        });
    }

    private void LoadPriceHistory()
    {
        using var db = new AppDbContext();
        var list = db.PriceHistories
            .Where(h => h.PropertyId == _propertyId)
            .OrderByDescending(h => h.Id)
            .ToList();

        PriceHistoryGrid.ItemsSource = list.Select((h, idx) => new
        {
            Index = idx + 1,
            TimeStr = h.ChangedAt.ToString("dd/MM/yyyy HH:mm"),
            h.ItemName,
            h.OldValue,
            h.NewValue,
            h.Note
        }).ToList();
    }

    private void MotelPrice_Changed(object? sender, TextChangedEventArgs e) => UpdateMotelPreview();

    private void UpdateMotelPreview()
    {
        if (MotelPreviewHourly == null) return;
        int.TryParse(FirstHoursCountBox.Text, out var fhc);
        decimal.TryParse(FirstHoursPriceBox.Text, out var fhp);
        decimal.TryParse(ExtraHourPriceBox.Text, out var ehp);
        decimal.TryParse(OvernightPriceBox.Text, out var onp);
        decimal.TryParse(DailyPriceBox.Text, out var dp);
        if (fhc <= 0) fhc = 1;

        MotelPreviewHourly.Text = $"{fhp:N0}đ / {fhc}h";
        MotelPreviewExtra.Text = $"+{ehp:N0}đ / giờ tiếp theo";
        MotelPreviewOvernight.Text = $"{onp:N0}đ";
        MotelPreviewDaily.Text = $"{dp:N0}đ";
    }

    private void SaveMotel_Click(object? sender, RoutedEventArgs e)
    {
        using var db = new AppDbContext();
        var p = db.Properties.Find(_propertyId);
        if (p == null) return;

        if (int.TryParse(FirstHoursCountBox.Text, out var fhc) && fhc > 0) p.FirstHoursCount = fhc;
        if (decimal.TryParse(FirstHoursPriceBox.Text, out var fhp) && fhp >= 0) p.FirstHoursPrice = fhp;
        if (decimal.TryParse(ExtraHourPriceBox.Text, out var ehp) && ehp >= 0) p.ExtraHourPrice = ehp;
        if (int.TryParse(RoundingMinutesBox.Text, out var rm) && rm >= 0) p.RoundingMinutes = rm;
        if (decimal.TryParse(OvernightPriceBox.Text, out var onp) && onp >= 0) p.OvernightPrice = onp;
        if (decimal.TryParse(DailyPriceBox.Text, out var dp) && dp >= 0) p.DailyPrice = dp;

        db.SaveChanges();
        SavedMotelMsg.IsVisible = true;
    }

    private void SaveBank_Click(object? sender, RoutedEventArgs e)
    {
        using var db = new AppDbContext();
        var p = db.Properties.Find(_propertyId);
        if (p == null) return;

        p.BankName = (BankNameBox.Text ?? "").Trim();
        p.BankAccountNumber = (BankAccBox.Text ?? "").Trim();
        p.BankAccountHolder = (BankHolderBox.Text ?? "").Trim();
        db.SaveChanges();
        SavedBankMsg.IsVisible = true;
    }

    private void SaveIoT_Click(object? sender, RoutedEventArgs e) => SavedIoTMsg.IsVisible = true;

    private void LoadOcrSettings()
    {
        var cfg = MeterOcrService.LoadConfig();
        OcrModeCombo.SelectedIndex = cfg.Mode switch
        {
            MeterOcrMode.AutoCloudWithOfflineFallback => 1,
            MeterOcrMode.CloudVision => 2,
            _ => 0
        };
        OcrProviderCombo.SelectedIndex = cfg.CloudProvider == "OpenAICompatible" ? 1 : 0;
        OcrApiKeyBox.Text = cfg.ApiKey;
        OcrModelBox.Text = string.IsNullOrWhiteSpace(cfg.ModelName) ? "gemini-2.5-flash" : cfg.ModelName;
        OcrEndpointBox.Text = string.IsNullOrWhiteSpace(cfg.CustomEndpoint) ? "https://api.openai.com/v1/chat/completions" : cfg.CustomEndpoint;
        OcrCloudConfigPanel.IsVisible = OcrModeCombo.SelectedIndex != 0;
    }

    private void OcrMode_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (OcrCloudConfigPanel != null)
            OcrCloudConfigPanel.IsVisible = OcrModeCombo.SelectedIndex != 0;
    }

    private MeterOcrConfig CollectOcrConfigFromUi()
    {
        return new MeterOcrConfig
        {
            Mode = OcrModeCombo.SelectedIndex switch
            {
                1 => MeterOcrMode.AutoCloudWithOfflineFallback,
                2 => MeterOcrMode.CloudVision,
                _ => MeterOcrMode.OfflineCpu
            },
            CloudProvider = OcrProviderCombo.SelectedIndex == 1 ? "OpenAICompatible" : "Gemini",
            ApiKey = (OcrApiKeyBox.Text ?? string.Empty).Trim(),
            ModelName = string.IsNullOrWhiteSpace(OcrModelBox.Text) ? "gemini-2.5-flash" : OcrModelBox.Text.Trim(),
            CustomEndpoint = string.IsNullOrWhiteSpace(OcrEndpointBox.Text) ? "https://api.openai.com/v1/chat/completions" : OcrEndpointBox.Text.Trim()
        };
    }

    private void SaveOcrSettings_Click(object? sender, RoutedEventArgs e)
    {
        var cfg = CollectOcrConfigFromUi();
        MeterOcrService.SaveConfig(cfg);
        SavedOcrMsg.Text = $"✓ Đã lưu cấu hình OCR ({MeterOcrService.GetModeSummary(cfg)})!";
        SavedOcrMsg.IsVisible = true;
    }

    private async void TestOcrSettings_Click(object? sender, RoutedEventArgs e)
    {
        TestOcrSettingsBtn.IsEnabled = false;
        SavedOcrMsg.Text = "Đang chạy thử OCR trên ảnh mẫu...";
        SavedOcrMsg.IsVisible = true;
        try
        {
            var cfg = CollectOcrConfigFromUi();
            MeterOcrService.SaveConfig(cfg);
            var (ok, message) = await MeterOcrService.TestOcrSetupAsync();
            SavedOcrMsg.Text = ok ? $"✓ {message}" : $"⚠ {message}";
        }
        finally
        {
            TestOcrSettingsBtn.IsEnabled = true;
        }
    }

    private void SaveAccount_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.ManageSettings)) return;
        using var db = new AppDbContext();
        var p = db.Properties.Find(_propertyId);
        if (p == null) return;

        if (!string.IsNullOrWhiteSpace(PropNameBox.Text)) p.Name = PropNameBox.Text.Trim();
        p.Address = (PropAddressBox.Text ?? "").Trim();

        var ownerStaff = db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault(s => s.Role == "Chủ nhà" || s.Role == "Quản lý")
                         ?? db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
        bool passwordChanged = false;
        if (ownerStaff != null)
        {
            var newPhone = (OwnerPhoneBox.Text ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(newPhone))
                ownerStaff.Phone = newPhone;

            var newPass = (NewPasswordBox.Text ?? "").Trim();
            if (!string.IsNullOrEmpty(newPass))
            {
                if (!PasswordHasher.ValidatePasswordStrength(newPass, out string err))
                {
                    SavedAccountMsg.Text = err;
                    SavedAccountMsg.IsVisible = true;
                    return;
                }
                ownerStaff.Password = PasswordHasher.HashPassword(newPass);
                NewPasswordBox.Text = "";
                passwordChanged = true;
            }
        }

        db.SaveChanges();
        AuditService.Log("Cập nhật tài khoản & cơ sở", p.Name, passwordChanged ? "Đã cập nhật thông tin cơ sở và đổi mật khẩu" : "Đã cập nhật thông tin cơ sở", _propertyId);
        ElectricHeaderTitle.Text = $"Giá điện · {p.Name}";
        SavedAccountMsg.Text = "✓ Đã lưu thông tin cơ sở, SĐT & mật khẩu!";
        SavedAccountMsg.IsVisible = true;
    }

    private async void RestoreDb_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.BackupRestore))
        {
            SavedAccountMsg.Text = "Bạn không có quyền khôi phục cơ sở dữ liệu.";
            SavedAccountMsg.IsVisible = true;
            return;
        }
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn file sao lưu Sổ Trọ (.db)",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("SQLite Database") { Patterns = new[] { "*.db" } } }
        });
        if (files.Count == 0) return;

        var srcPath = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath)) return;

        var confirm = new ConfirmDialog(
            "Khôi phục dữ liệu",
            "Hệ thống sẽ tự động sao lưu dự phòng dữ liệu hiện tại trước khi khôi phục từ tệp đã chọn. Tiếp tục?",
            "Khôi phục");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        if (AutoBackupService.RestoreDatabase(srcPath, out string safetyBackupPath, out string err))
        {
            SavedAccountMsg.Text = string.IsNullOrEmpty(safetyBackupPath)
                ? "✓ Khôi phục thành công! Hãy khởi động lại ứng dụng để nạp dữ liệu mới."
                : $"✓ Khôi phục thành công! Bản dự phòng cũ được lưu tại: {safetyBackupPath}\nHãy khởi động lại ứng dụng để nạp dữ liệu mới.";
            SavedAccountMsg.IsVisible = true;
        }
        else
        {
            SavedAccountMsg.Text = $"Lỗi khôi phục: {err}";
            SavedAccountMsg.IsVisible = true;
        }
    }

    private async void ResetEmptyDb_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.BackupRestore))
        {
            SavedAccountMsg.Text = "Bạn không có quyền khởi tạo lại dữ liệu.";
            SavedAccountMsg.IsVisible = true;
            return;
        }
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var confirm = new ConfirmDialog(
            "Khởi tạo dữ liệu trống",
            "Hệ thống sẽ tự động sao lưu dự phòng trước, sau đó xoá toàn bộ phòng, khách thuê, hoá đơn, hợp đồng, công-tơ, thuê giờ, minibar mẫu để bắt đầu cho nhà trọ mới? (Giữ lại tên cơ sở và tài khoản nhân viên)",
            "Xoá & làm sạch");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        AutoBackupService.RunBackupNow(out string preResetBackup, out _, label: "PreReset");

        using var db = new AppDbContext();
        db.Roommates.RemoveRange(db.Roommates);
        db.Tenants.RemoveRange(db.Tenants);
        db.MeterReadings.RemoveRange(db.MeterReadings);
        db.Invoices.RemoveRange(db.Invoices);
        db.Contracts.RemoveRange(db.Contracts);
        db.Expenses.RemoveRange(db.Expenses);
        db.MaintenanceTickets.RemoveRange(db.MaintenanceTickets);
        db.RoomBookings.RemoveRange(db.RoomBookings);
        db.HourlyStays.RemoveRange(db.HourlyStays);
        db.ShiftHandovers.RemoveRange(db.ShiftHandovers);
        db.RoomAssets.RemoveRange(db.RoomAssets);
        db.PriceHistories.RemoveRange(db.PriceHistories);
        db.Rooms.RemoveRange(db.Rooms);
        db.SaveChanges();

        AuditService.Log("Khởi tạo dữ liệu trống", "Toàn hệ thống",
            string.IsNullOrEmpty(preResetBackup) ? "Đã làm sạch dữ liệu mẫu" : $"Đã làm sạch dữ liệu mẫu · Backup trước khi xoá: {Path.GetFileName(preResetBackup)}",
            _propertyId);

        SavedAccountMsg.Text = string.IsNullOrEmpty(preResetBackup)
            ? "✓ Đã làm sạch toàn bộ dữ liệu mẫu! Bạn có thể bắt đầu tạo phòng thật cho nhà trọ."
            : $"✓ Đã làm sạch dữ liệu mẫu! Bản dự phòng cũ: {Path.GetFileName(preResetBackup)}";
        SavedAccountMsg.IsVisible = true;
    }

    private void BackupDb_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.HasPermission(AppPermission.BackupRestore))
        {
            SavedAccountMsg.Text = "Bạn không có quyền sao lưu cơ sở dữ liệu.";
            SavedAccountMsg.IsVisible = true;
            return;
        }

        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        if (AutoBackupService.RunBackupNow(out string savedPath, out string err, targetFolderOverride: desktop, label: "ManualBackup"))
        {
            AuditService.Log("Sao lưu CSDL thủ công", Path.GetFileName(savedPath), $"Đường dẫn: {desktop}", _propertyId);
            SavedAccountMsg.Text = $"✓ Đã sao lưu an toàn (Online Backup + Integrity Check) ra Desktop: {Path.GetFileName(savedPath)}";
            SavedAccountMsg.IsVisible = true;
        }
        else
        {
            SavedAccountMsg.Text = $"Lỗi sao lưu: {err}";
            SavedAccountMsg.IsVisible = true;
        }
    }

    private void LoadUpdateSettings()
    {
        var cfg = AutoUpdateService.Shared.LoadConfig();
        CurrentVersionBadgeText.Text = "v" + AutoUpdateService.GetCurrentAppVersion();
        UpdateFeedUrlBox.Text = cfg.FeedUrl;
        UpdateAutoCheckBox.IsChecked = cfg.AutoCheckOnStartup;
        UpdateForceMandatoryBox.IsChecked = cfg.ForceMandatory;
        UpdateFeedPreviewBox.Text = string.IsNullOrWhiteSpace(cfg.FeedUrl)
            ? "Chưa cấu hình đường dẫn update.json.\nVí dụ:\n• https://domain.com/unistay/update.json\n• \\\\192.168.1.10\\Shared\\UniStay\\update.json\n• D:\\UniStayReleases\\update.json"
            : $"Nguồn đang lưu: {cfg.FeedUrl}\nBấm \"Kiểm tra kết nối\" để xem thông tin bản phát hành mới nhất.";
    }

    private async void BrowseUpdateFeed_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn tệp update.json",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Update Manifest (update.json)") { Patterns = new[] { "*.json" } } }
        });
        if (files.Count > 0)
        {
            UpdateFeedUrlBox.Text = files[0].TryGetLocalPath() ?? files[0].Path.LocalPath;
        }
    }

    private void SaveUpdateConfig_Click(object? sender, RoutedEventArgs e)
    {
        var cfg = new UpdatePolicyConfig(
            FeedUrl: (UpdateFeedUrlBox.Text ?? string.Empty).Trim(),
            AutoCheckOnStartup: UpdateAutoCheckBox.IsChecked == true,
            ForceMandatory: UpdateForceMandatoryBox.IsChecked == true);
        AutoUpdateService.Shared.SaveConfig(cfg);
        SavedUpdateMsg.Text = "✓ Đã lưu cấu hình cập nhật ứng dụng!";
        SavedUpdateMsg.IsVisible = true;
    }

    private async void TestUpdateFeed_Click(object? sender, RoutedEventArgs e)
    {
        var url = (UpdateFeedUrlBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            UpdateFeedPreviewBox.Text = "Vui lòng nhập URL HTTP/HTTPS hoặc đường dẫn update.json để kiểm tra.";
            return;
        }

        TestFeedBtn.IsEnabled = false;
        UpdateFeedPreviewBox.Text = "Đang kết nối và đọc update.json...";
        try
        {
            var res = await AutoUpdateService.Shared.CheckForUpdateAsync(url, null, UpdateForceMandatoryBox.IsChecked == true);
            if (!res.Success)
            {
                UpdateFeedPreviewBox.Text = $"LỖI: {res.ErrorMessage}";
                return;
            }

            UpdateFeedPreviewBox.Text =
                $"Trạng thái:      {(res.UpdateAvailable ? "CÓ BẢN CẬP NHẬT MỚI!" : "Đang là phiên bản mới nhất ✓")}\n" +
                $"Phiên bản máy:   v{res.CurrentVersion}\n" +
                $"Bản trên server: v{res.LatestVersion}\n" +
                $"Bắt buộc:        {(res.IsMandatory ? "Có" : "Không")}\n" +
                $"Gói tải về:      {res.PackageSource ?? "(trống)"}\n" +
                $"SHA-256:         {res.ExpectedSha256 ?? "(không có)"}\n" +
                $"Ghi chú phát hành:\n{(string.IsNullOrWhiteSpace(res.ReleaseNotes) ? "(không có)" : res.ReleaseNotes)}";
        }
        finally
        {
            TestFeedBtn.IsEnabled = true;
        }
    }

    private async void CheckAndUpdateNow_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        SaveUpdateConfig_Click(sender, e);

        var cfg = AutoUpdateService.Shared.LoadConfig();
        if (string.IsNullOrWhiteSpace(cfg.FeedUrl))
        {
            var diag = new UpdateDialog(AutoUpdateService.Shared, "Vui lòng nhập đường dẫn update.json trước khi kiểm tra cập nhật.");
            await diag.ShowDialog(owner);
            LoadUpdateSettings();
            return;
        }

        CheckAndUpdateNowBtn.IsEnabled = false;
        try
        {
            var res = await AutoUpdateService.Shared.CheckForUpdateAsync(cfg.FeedUrl, null, cfg.ForceMandatory);
            if (res.Success && res.UpdateAvailable)
            {
                var dlg = new UpdateDialog(res, AutoUpdateService.Shared);
                await dlg.ShowDialog(owner);
            }
            else if (!res.Success)
            {
                UpdateFeedPreviewBox.Text = $"LỖI: {res.ErrorMessage}";
                var diag = new UpdateDialog(AutoUpdateService.Shared, $"Không thể kiểm tra cập nhật:\n{res.ErrorMessage}");
                await diag.ShowDialog(owner);
            }
            else
            {
                UpdateFeedPreviewBox.Text = $"✓ Sổ Trọ v{res.CurrentVersion} đang là phiên bản mới nhất (Server: v{res.LatestVersion}).";
                SavedUpdateMsg.Text = $"✓ Bạn đang dùng phiên bản mới nhất (v{res.CurrentVersion}).";
                SavedUpdateMsg.IsVisible = true;
            }
        }
        finally
        {
            CheckAndUpdateNowBtn.IsEnabled = true;
        }
    }
}

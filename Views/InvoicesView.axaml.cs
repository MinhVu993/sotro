using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Controls;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class InvoicesView : UserControl
{
    private readonly int _propertyId;
    private string _filter = "All";
    private string _selectedPeriod = "12/2026";
    private bool _isReady;

    public InvoicesView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        PeriodCombo.SelectedIndex = 0;
        _isReady = true;
        LoadInvoices();
    }

    private void PeriodCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isReady) return;
        if (PeriodCombo.SelectedItem is ComboBoxItem item && item.Tag is string period)
        {
            _selectedPeriod = period;
            HeaderTitle.Text = period == "ALL" ? "Hoá đơn · Tất cả các kỳ" : $"Hoá đơn · Kỳ {period}";
            LoadInvoices();
        }
    }

    private void LoadInvoices()
    {
        using var db = new AppDbContext();
        var query = db.Invoices.Include(i => i.Room).Where(i => i.PropertyId == _propertyId);
        if (_selectedPeriod != "ALL") query = query.Where(i => i.Period == _selectedPeriod);
        var all = query.OrderBy(i => i.Room!.Name).ToList();

        var activeInvoices = all.Where(i => i.Status != InvoiceStatus.Cancelled).ToList();
        KpiSent.Text = $"{activeInvoices.Count(i => i.SentToTenant)}/{activeInvoices.Count}";
        KpiIssued.Text = $"{activeInvoices.Sum(i => i.TotalAmount):N0}đ";
        KpiPaid.Text = $"{activeInvoices.Sum(i => i.PaidAmount):N0}đ";
        KpiDebt.Text = $"{activeInvoices.Sum(i => i.RemainingAmount):N0}đ";

        var prop = db.Properties.Find(_propertyId);
        decimal fallbackWater = prop?.WaterUnitPrice ?? 100000;
        decimal fallbackWifi = prop?.WifiFee ?? 100000;
        decimal fallbackTrash = prop?.TrashFee ?? 30000;

        var kw = (SearchBox.Text ?? "").Trim().ToLower();
        InvoicesGrid.ItemsSource = all.Where(i =>
            (_filter == "All"
             || (_filter == "Unpaid" && i.Status == InvoiceStatus.Unpaid)
             || (_filter == "Partial" && i.Status == InvoiceStatus.Partial)
             || (_filter == "Paid" && i.Status == InvoiceStatus.Paid))
            && (string.IsNullOrEmpty(kw) || i.TenantName.ToLower().Contains(kw) || (i.Room?.Name.ToLower().Contains(kw) ?? false)))
            .Select((i, idx) =>
            {
                bool isShortStay = i.Note.StartsWith("Lưu trú", StringComparison.OrdinalIgnoreCase);
                decimal water = i.HasFeeSnapshot ? i.WaterAmount : fallbackWater;
                decimal wifi = i.HasFeeSnapshot ? i.WifiAmount : fallbackWifi;
                decimal trash = i.HasFeeSnapshot ? i.TrashAmount : fallbackTrash;
                decimal parking = isShortStay ? 0 : (i.HasFeeSnapshot ? i.ParkingAmount : Math.Max(0, i.OtherFees - fallbackWater - fallbackWifi - fallbackTrash));
                return new
                {
                    Index = idx + 1,
                    i.Id,
                    i.TenantName,
                    RoomName = $"P.{i.Room?.Name}",
                    RentStr = $"{i.RoomRent:N0}đ",
                    ElectricStr = isShortStay ? "—" : $"{i.ElectricAmount:N0}đ ({i.ElectricKwh}kWh)",
                    WaterStr = isShortStay ? "—" : $"{water:N0}đ",
                    WifiStr = isShortStay ? "—" : $"{wifi:N0}đ",
                    TrashStr = isShortStay ? "—" : $"{trash:N0}đ",
                    ParkingStr = isShortStay ? "—" : (parking > 0 ? $"{parking:N0}đ" : "0đ"),
                    TotalStr = $"{i.TotalAmount:N0}đ",
                    DebtStr = $"{i.RemainingAmount:N0}đ",
                    i.StatusLabel,
                    StatusBg = i.Status switch
                    {
                        InvoiceStatus.Paid => new SolidColorBrush(Color.Parse("#E8F5EE")),
                        InvoiceStatus.Partial => new SolidColorBrush(Color.Parse("#FFF7ED")),
                        InvoiceStatus.Cancelled => new SolidColorBrush(Color.Parse("#F3F4F6")),
                        _ => new SolidColorBrush(Color.Parse("#FFF1F2"))
                    },
                    StatusFg = i.Status switch
                    {
                        InvoiceStatus.Paid => new SolidColorBrush(Color.Parse("#1D4B32")),
                        InvoiceStatus.Partial => new SolidColorBrush(Color.Parse("#C2410C")),
                        InvoiceStatus.Cancelled => new SolidColorBrush(Color.Parse("#6B7280")),
                        _ => new SolidColorBrush(Color.Parse("#BE123C"))
                    }
                };
            }).ToList();
    }

    private void Filter_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            _filter = tag;
            foreach (var b in new[] { InvFilterAllBtn, InvFilterUnpaidBtn, InvFilterPartialBtn, InvFilterPaidBtn })
            {
                bool active = b == btn;
                b.Classes.Set("dark-pill", active);
                b.Classes.Set("ghost", !active);
            }
            LoadInvoices();
        }
    }

    private void SearchBox_TextChanged(object? sender, TextChangedEventArgs e) => LoadInvoices();

    private async void PrintInvoice_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int id && TopLevel.GetTopLevel(this) is Window owner)
        {
            using var db = new AppDbContext();
            var inv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == id);
            var prop = db.Properties.Find(_propertyId);
            if (inv != null && prop != null)
            {
                var dlg = new InvoiceReceiptDialog(inv, prop);
                await dlg.ShowDialog(owner);
            }
        }
    }

    private async void CollectPayment_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageInvoices, _propertyId)) return;
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var inv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == id);
        if (inv == null || inv.Status == InvoiceStatus.Cancelled || inv.RemainingAmount <= 0) return;

        var dlg = new PartialPaymentDialog(inv);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        using var tx = db.Database.BeginTransaction();
        decimal applied = Math.Min(inv.RemainingAmount, dlg.PaymentAmount);
        inv.PaidAmount = Math.Min(inv.TotalAmount, inv.PaidAmount + applied);
        inv.Status = inv.PaidAmount >= inv.TotalAmount ? InvoiceStatus.Paid : InvoiceStatus.Partial;
        inv.SentToTenant = true;
        if (!string.IsNullOrWhiteSpace(dlg.PaymentNote)) inv.Note = dlg.PaymentNote;

        db.Payments.Add(new Payment
        {
            PropertyId = _propertyId,
            InvoiceId = inv.Id,
            Amount = applied,
            PaidAt = DateTime.Now,
            Method = "Thu trực tiếp",
            Note = dlg.PaymentNote,
            RecordedBy = AuditService.CurrentUser
        });

        db.SaveChanges();
        tx.Commit();

        AuditService.Log(
            "Ghi nhận thanh toán hoá đơn",
            $"P.{inv.Room?.Name} ({inv.Period})",
            $"Thu {applied:N0}đ · Đã thu {inv.PaidAmount:N0}đ / {inv.TotalAmount:N0}đ · Còn nợ {inv.RemainingAmount:N0}đ",
            _propertyId);
        LoadInvoices();
        ShowToast($"✓ Đã ghi nhận thu {applied:N0}đ cho P.{inv.Room?.Name}.");
    }

    private async void CancelInvoice_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageInvoices, _propertyId)) return;
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var inv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == id);
        if (inv == null || inv.Status == InvoiceStatus.Cancelled) return;

        if (inv.PaidAmount > 0)
        {
            ShowToast("Không thể huỷ hoá đơn đã phát sinh thanh toán. Vui lòng tạo khoản điều chỉnh riêng.");
            return;
        }

        var confirm = new ConfirmDialog("Huỷ hoá đơn", $"Bạn có chắc chắn muốn huỷ hoá đơn kỳ {inv.Period} của P.{inv.Room?.Name} ({inv.TotalAmount:N0}đ)?", "Huỷ hoá đơn");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        using var tx = db.Database.BeginTransaction();
        inv.Status = InvoiceStatus.Cancelled;
        inv.Note = string.IsNullOrWhiteSpace(inv.Note) ? "Đã huỷ hoá đơn" : $"{inv.Note} · Đã huỷ";
        db.SaveChanges();
        tx.Commit();

        AuditService.Log("Huỷ hoá đơn", $"P.{inv.Room?.Name} ({inv.Period})", $"Đã huỷ hoá đơn #{inv.Id} ({inv.TotalAmount:N0}đ)", _propertyId);
        LoadInvoices();
        ShowToast($"Đã huỷ hoá đơn P.{inv.Room?.Name} kỳ {inv.Period}.");
    }

    private async void CopyZalo_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard == null) return;

        using var db = new AppDbContext();
        var inv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == id);
        var prop = db.Properties.Find(_propertyId);
        if (inv == null || prop == null) return;

        bool isShortStay = inv.Note.StartsWith("Lưu trú", StringComparison.OrdinalIgnoreCase);
        decimal water = inv.HasFeeSnapshot ? inv.WaterAmount : prop.WaterUnitPrice;
        decimal wifi = inv.HasFeeSnapshot ? inv.WifiAmount : prop.WifiFee;
        decimal trash = inv.HasFeeSnapshot ? inv.TrashAmount : prop.TrashFee;
        decimal parking = isShortStay ? 0 : (inv.HasFeeSnapshot ? inv.ParkingAmount : Math.Max(0, inv.OtherFees - prop.WaterUnitPrice - prop.WifiFee - prop.TrashFee));
        var msg = isShortStay
            ? $"🏠 PHIẾU THU TIỀN PHÒNG - {prop.Name.ToUpperInvariant()}\n" +
              $"Phòng: P.{inv.Room?.Name} · Khách: {inv.TenantName}\n" +
              $"Thời gian: {inv.Note.Replace("Lưu trú ", "").Trim()}\n" +
              $"------------------------\n" +
              $"• Tiền phòng: {inv.RoomRent:N0}đ\n" +
              $"👉 TỔNG THANH TOÁN: {inv.TotalAmount:N0}đ\n" +
              $"🏦 Chuyển khoản: {prop.BankName} - {prop.BankAccountNumber} ({prop.BankAccountHolder})"
            : $"🏠 THÔNG BÁO TIỀN PHÒNG KỲ {inv.Period} - {prop.Name.ToUpperInvariant()}\n" +
              $"Phòng: P.{inv.Room?.Name} · Khách thuê: {inv.TenantName}\n" +
              $"------------------------\n" +
              $"• Tiền phòng: {inv.RoomRent:N0}đ\n" +
              $"• Tiền điện ({inv.ElectricKwh} kWh): {inv.ElectricAmount:N0}đ\n" +
              $"• Tiền nước: {water:N0}đ\n" +
              $"• Wifi: {wifi:N0}đ · Rác: {trash:N0}đ\n" +
              (parking > 0 ? $"• Phí gửi xe / khác: {parking:N0}đ\n" : "") +
              $"------------------------\n" +
              $"👉 TỔNG CỘNG: {inv.TotalAmount:N0}đ\n" +
              (inv.PaidAmount > 0 ? $"✅ Đã thanh toán: {inv.PaidAmount:N0}đ · CÒN NỢ: {inv.RemainingAmount:N0}đ\n" : "") +
              $"📅 Hạn thanh toán: {inv.DueDate:dd/MM/yyyy}\n" +
              $"🏦 Chuyển khoản: {prop.BankName} - {prop.BankAccountNumber} ({prop.BankAccountHolder})\n" +
              $"Nội dung CK: P{inv.Room?.Name} T{inv.Period}";

        await clipboard.SetTextAsync(msg);
        inv.SentToTenant = true;
        db.SaveChanges();
        LoadInvoices();
        ShowToast($"Đã chép tin nhắn Zalo cho P.{inv.Room?.Name} (Ctrl+V để dán gửi khách).");
    }

    private void CopyQrImageZalo_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var inv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == id);
        var prop = db.Properties.Find(_propertyId);
        if (inv == null || prop == null) return;

        using var cardBmp = ClipboardImageHelper.RenderInvoiceCardBitmap(inv, prop);
        if (ClipboardImageHelper.CopyBitmapToClipboard(cardBmp))
        {
            inv.SentToTenant = true;
            db.SaveChanges();
            LoadInvoices();
            ShowToast($"Đã copy ảnh Phiếu thu + VietQR của P.{inv.Room?.Name}! Mở Zalo nhấn Ctrl + V để gửi.");
        }
    }

    private async void BankReconcile_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new BankReconcileDialog(_propertyId);
        if (await dlg.ShowDialog<bool>(owner))
        {
            LoadInvoices();
            ShowToast($"Đã tự động gạch nợ thành công {dlg.ReconciledCount} hoá đơn từ sao kê ngân hàng!");
        }
    }

    private void CreateInvoice_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageInvoices, _propertyId)) return;
        string targetPeriod = _selectedPeriod == "ALL" ? DateTime.Today.ToString("MM/yyyy") : _selectedPeriod;
        using var db = new AppDbContext();
        var prop = db.Properties.Find(_propertyId);
        if (prop == null) return;

        var activeHourlyRoomIds = db.HourlyStays
            .Where(s => s.PropertyId == _propertyId && s.Status == "Đang ở")
            .Select(s => s.RoomId)
            .ToHashSet();
        var occupiedRooms = db.Rooms
            .Where(r => r.PropertyId == _propertyId && r.Status == RoomStatus.Occupied && !activeHourlyRoomIds.Contains(r.Id))
            .ToList();
        var existingRoomIds = db.Invoices
            .Where(i => i.PropertyId == _propertyId && i.Period == targetPeriod && i.Status != InvoiceStatus.Cancelled && !i.Note.StartsWith("Lưu trú"))
            .Select(i => i.RoomId)
            .ToHashSet();

        int created = 0;
        int missingMeterRooms = 0;
        int proratedRooms = 0;

        // Parse period MM/yyyy for prorated rent calculation
        int pMonth = DateTime.Today.Month;
        int pYear = DateTime.Today.Year;
        var pParts = targetPeriod.Split('/');
        if (pParts.Length == 2 && int.TryParse(pParts[0], out var pm) && int.TryParse(pParts[1], out var py))
        {
            pMonth = pm;
            pYear = py;
        }
        int daysInPeriod = DateTime.DaysInMonth(pYear, pMonth);

        using var tx = db.Database.BeginTransaction();
        foreach (var r in occupiedRooms.Where(r => !existingRoomIds.Contains(r.Id)))
        {
            var tenant = db.Tenants.FirstOrDefault(t => t.RoomId == r.Id && !t.IsDeleted);
            var meter = db.MeterReadings.FirstOrDefault(m => m.RoomId == r.Id && m.Period == targetPeriod && m.MeterType == "Electric");
            if (meter == null) missingMeterRooms++;

            int kwh = meter?.Consumption ?? 0;
            decimal elecAmt = BillingCalculator.CalculateElectricAmount(kwh, prop);

            int occupants = Math.Max(1, tenant?.OccupantsCount ?? 1);
            int vehicles = Math.Max(0, tenant?.VehiclesCount ?? 0);

            decimal waterAmt;
            if (prop.WaterPricingMode.Contains("m³", StringComparison.OrdinalIgnoreCase))
            {
                var waterMeter = db.MeterReadings.FirstOrDefault(m => m.RoomId == r.Id && m.Period == targetPeriod && m.MeterType == "Water");
                waterAmt = (waterMeter?.Consumption ?? 0) * prop.WaterPricePerM3;
            }
            else
            {
                waterAmt = prop.WaterUnitPrice * occupants;
            }

            decimal wifiAmt = prop.WifiFee;
            decimal trashAmt = prop.TrashFee;
            decimal parkingAmt = prop.ParkingFeePerVehicle * vehicles;
            decimal other = waterAmt + wifiAmt + trashAmt + parkingAmt;

            // Tính tiền phòng lẻ ngày (Prorated Rent) nếu khách mới vào ở giữa tháng của kỳ phát hành
            decimal roomRent = r.MonthlyRent;
            var notes = new System.Collections.Generic.List<string>();
            if (tenant != null && tenant.MoveInDate.Year == pYear && tenant.MoveInDate.Month == pMonth && tenant.MoveInDate.Day > 1)
            {
                int stayedDays = Math.Max(1, daysInPeriod - tenant.MoveInDate.Day + 1);
                roomRent = Math.Round((r.MonthlyRent / daysInPeriod) * stayedDays / 1000m) * 1000m;
                notes.Add($"Tính lẻ {stayedDays}/{daysInPeriod} ngày (vào {tenant.MoveInDate:dd/MM})");
                proratedRooms++;
            }
            if (meter == null) notes.Add("Chưa có chỉ số điện kỳ này");

            db.Invoices.Add(new Invoice
            {
                PropertyId = _propertyId,
                RoomId = r.Id,
                TenantName = tenant?.FullName ?? "Khách thuê",
                Period = targetPeriod,
                RoomRent = roomRent,
                ElectricKwh = kwh,
                ElectricAmount = elecAmt,
                WaterAmount = waterAmt,
                WifiAmount = wifiAmt,
                TrashAmount = trashAmt,
                ParkingAmount = parkingAmt,
                OtherFees = other,
                PaidAmount = 0,
                DueDate = DateTime.Today.AddDays(5),
                SentToTenant = false,
                Status = InvoiceStatus.Unpaid,
                Note = string.Join(" · ", notes)
            });
            created++;
        }
        db.SaveChanges();
        tx.Commit();
        if (created > 0)
        {
            AuditService.Log("Phát hành hoá đơn hàng loạt", $"Kỳ {targetPeriod}", $"Tạo {created} hoá đơn mới", _propertyId);
        }
        LoadInvoices();

        string extraMsg = "";
        if (proratedRooms > 0) extraMsg += $" ({proratedRooms} phòng tính lẻ ngày)";
        if (missingMeterRooms > 0) extraMsg += $" ({missingMeterRooms} phòng chưa ghi điện)";

        ShowToast(created > 0
            ? $"Đã phát hành {created} hoá đơn kỳ {targetPeriod}{extraMsg}"
            : $"Tất cả phòng đang thuê đã có hoá đơn kỳ {targetPeriod}.");
    }

    private void ShowToast(string msg)
    {
        ToastText.Text = msg;
        ToastText.IsVisible = true;
    }
}

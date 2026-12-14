using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;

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

        KpiSent.Text = $"{all.Count(i => i.SentToTenant)}/{all.Count}";
        KpiIssued.Text = $"{all.Sum(i => i.TotalAmount):N0}đ";
        KpiPaid.Text = $"{all.Sum(i => i.PaidAmount):N0}đ";
        KpiDebt.Text = $"{all.Sum(i => i.RemainingAmount):N0}đ";

        var prop = db.Properties.Find(_propertyId);
        decimal waterFee = prop?.WaterUnitPrice ?? 100000;
        decimal wifiFee = prop?.WifiFee ?? 100000;
        decimal trashFee = prop?.TrashFee ?? 30000;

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
                decimal parking = isShortStay ? 0 : Math.Max(0, i.OtherFees - waterFee - wifiFee - trashFee);
                return new
                {
                    Index = idx + 1,
                    i.Id,
                    i.TenantName,
                    RoomName = $"P.{i.Room?.Name}",
                    RentStr = $"{i.RoomRent:N0}đ",
                    ElectricStr = isShortStay ? "—" : $"{i.ElectricAmount:N0}đ ({i.ElectricKwh}kWh)",
                    WaterStr = isShortStay ? "—" : $"{waterFee:N0}đ",
                    WifiStr = isShortStay ? "—" : $"{wifiFee:N0}đ",
                    TrashStr = isShortStay ? "—" : $"{trashFee:N0}đ",
                    ParkingStr = isShortStay ? "—" : (parking > 0 ? $"{parking:N0}đ" : "0đ"),
                    TotalStr = $"{i.TotalAmount:N0}đ",
                    DebtStr = $"{i.RemainingAmount:N0}đ",
                    i.StatusLabel,
                    StatusBg = i.Status switch
                    {
                        InvoiceStatus.Paid => new SolidColorBrush(Color.Parse("#E8F5EE")),
                        InvoiceStatus.Partial => new SolidColorBrush(Color.Parse("#FFF7ED")),
                        _ => new SolidColorBrush(Color.Parse("#FFF1F2"))
                    },
                    StatusFg = i.Status switch
                    {
                        InvoiceStatus.Paid => new SolidColorBrush(Color.Parse("#1D4B32")),
                        InvoiceStatus.Partial => new SolidColorBrush(Color.Parse("#C2410C")),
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
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var inv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == id);
        if (inv == null || inv.RemainingAmount <= 0) return;

        var dlg = new PartialPaymentDialog(inv);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        inv.PaidAmount = Math.Min(inv.TotalAmount, inv.PaidAmount + dlg.PaymentAmount);
        inv.Status = inv.PaidAmount >= inv.TotalAmount ? InvoiceStatus.Paid : InvoiceStatus.Partial;
        inv.SentToTenant = true;
        if (!string.IsNullOrWhiteSpace(dlg.PaymentNote)) inv.Note = dlg.PaymentNote;
        db.SaveChanges();
        LoadInvoices();
        ShowToast($"✓ Đã ghi nhận thu {dlg.PaymentAmount:N0}đ cho P.{inv.Room?.Name}.");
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
        decimal parking = isShortStay ? 0 : Math.Max(0, inv.OtherFees - prop.WaterUnitPrice - prop.WifiFee - prop.TrashFee);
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
              $"• Tiền nước: {prop.WaterUnitPrice:N0}đ\n" +
              $"• Wifi: {prop.WifiFee:N0}đ · Rác: {prop.TrashFee:N0}đ\n" +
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
        ShowToast($"✓ Đã chép tin nhắn Zalo cho P.{inv.Room?.Name} (Ctrl+V để dán gửi khách).");
    }

    private void CreateInvoice_Click(object? sender, RoutedEventArgs e)
    {
        string targetPeriod = _selectedPeriod == "ALL" ? "12/2026" : _selectedPeriod;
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
            .Where(i => i.PropertyId == _propertyId && i.Period == targetPeriod && !i.Note.StartsWith("Lưu trú"))
            .Select(i => i.RoomId)
            .ToHashSet();

        int created = 0;
        int missingMeterRooms = 0;

        foreach (var r in occupiedRooms.Where(r => !existingRoomIds.Contains(r.Id)))
        {
            var tenant = db.Tenants.FirstOrDefault(t => t.RoomId == r.Id && !t.IsDeleted);
            var meter = db.MeterReadings.FirstOrDefault(m => m.RoomId == r.Id && m.Period == targetPeriod);
            if (meter == null) missingMeterRooms++;

            // NEVER fabricate 100 kWh when meter reading is missing! Use 0 and warn the landlord.
            int kwh = meter?.Consumption ?? 0;
            decimal elecAmt = kwh * prop.ElectricUnitPrice;

            int occupants = Math.Max(1, tenant?.OccupantsCount ?? 1);
            int vehicles = Math.Max(0, tenant?.VehiclesCount ?? 0);
            decimal other = (prop.WaterUnitPrice * occupants) + prop.WifiFee + prop.TrashFee + (prop.ParkingFeePerVehicle * vehicles);

            db.Invoices.Add(new Invoice
            {
                PropertyId = _propertyId,
                RoomId = r.Id,
                TenantName = tenant?.FullName ?? "Khách thuê",
                Period = targetPeriod,
                RoomRent = r.MonthlyRent,
                ElectricKwh = kwh,
                ElectricAmount = elecAmt,
                OtherFees = other,
                PaidAmount = 0,
                DueDate = DateTime.Today.AddDays(5),
                SentToTenant = false,
                Status = InvoiceStatus.Unpaid,
                Note = meter == null ? "Chưa có chỉ số điện kỳ này" : ""
            });
            created++;
        }
        db.SaveChanges();
        LoadInvoices();

        ShowToast(created > 0
            ? $"✓ Đã phát hành {created} hoá đơn kỳ {targetPeriod}" + (missingMeterRooms > 0 ? $" (⚠️ {missingMeterRooms} phòng chưa ghi điện = 0 kWh)" : "")
            : $"Tất cả phòng đang thuê đã có hoá đơn kỳ {targetPeriod}.");
    }

    private void ShowToast(string msg)
    {
        ToastText.Text = msg;
        ToastText.IsVisible = true;
    }
}

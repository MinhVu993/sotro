using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class ShiftHandoverDialog : Window
{
    private readonly int _propertyId;
    private DateTime _shiftStart;
    private readonly DateTime _shiftEnd = DateTime.Now;
    private decimal _cashRev;
    private decimal _transferRev;
    private decimal _cashExp;
    private int _staysCount;
    private bool _ready;

    public ShiftHandoverDialog(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();

        int hr = DateTime.Now.Hour;
        ShiftNameCombo.SelectedIndex = hr < 14 ? 0 : (hr < 22 ? 1 : 2);
        HandoverStaffBox.Text = AuditService.CurrentUser;

        using (var db = new AppDbContext())
        {
            var staffNames = db.StaffMembers.Where(s => s.IsActive).Select(s => s.FullName).ToList();
            if (!staffNames.Any()) staffNames.Add("Ca kế tiếp / Chủ nhà");
            ReceiverStaffCombo.ItemsSource = staffNames;
            ReceiverStaffCombo.SelectedIndex = 0;

            var lastShift = db.ShiftHandovers
                .Where(s => s.PropertyId == _propertyId)
                .OrderByDescending(s => s.EndTime)
                .FirstOrDefault();

            _shiftStart = lastShift?.EndTime ?? DateTime.Today;
            decimal openCash = lastShift?.ActualClosingCash ?? 500000;
            OpeningCashBox.Text = openCash.ToString("0");

            // Tính doanh thu các lượt trả phòng trong khung giờ ca này
            var stays = db.HourlyStays
                .Where(s => s.PropertyId == _propertyId && s.Status == "Đã trả phòng" && s.CheckOutTime >= _shiftStart && s.CheckOutTime <= _shiftEnd)
                .ToList();

            _staysCount = stays.Count;
            _cashRev = stays.Where(s => s.PaymentMethod != "Chuyển khoản").Sum(s => s.PaidAmount);
            _transferRev = stays.Where(s => s.PaymentMethod == "Chuyển khoản").Sum(s => s.PaidAmount);

            // Cộng chi phí phát sinh hôm nay (nếu chưa chốt trong ca trước)
            _cashExp = lastShift != null && lastShift.EndTime.Date == DateTime.Today
                ? 0
                : db.Expenses.Where(e => e.PropertyId == _propertyId && e.Date == DateTime.Today).Sum(e => e.Amount);
        }

        ShiftWindowBadge.Text = $"Từ {_shiftStart:HH:mm dd/MM} → {_shiftEnd:HH:mm dd/MM}";
        KpiCashRev.Text = $"{_cashRev:N0}đ";
        KpiStaysSub.Text = $"{_staysCount} lượt trả phòng trong ca";
        KpiTransferRev.Text = $"{_transferRev:N0}đ";
        KpiCashExp.Text = $"{_cashExp:N0}đ";

        decimal initOpen = decimal.TryParse(OpeningCashBox.Text, out var oc) ? oc : 0;
        ActualCashBox.Text = Math.Max(0, initOpen + _cashRev - _cashExp).ToString("0");

        _ready = true;
        RecalcCash();
        LoadHistory();
    }

    private void CashBox_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_ready) RecalcCash();
    }

    private void RecalcCash()
    {
        decimal.TryParse(OpeningCashBox.Text, out var open);
        decimal.TryParse(ActualCashBox.Text, out var actual);
        decimal expected = open + _cashRev - _cashExp;
        decimal diff = actual - expected;

        KpiExpectedCash.Text = $"{expected:N0}đ";
        if (diff == 0)
        {
            KpiDiffText.Text = "Chênh lệch: 0đ (Khớp két)";
            KpiDiffText.Foreground = new SolidColorBrush(Color.Parse("#145338"));
        }
        else if (diff > 0)
        {
            KpiDiffText.Text = $"Thừa két: +{diff:N0}đ";
            KpiDiffText.Foreground = new SolidColorBrush(Color.Parse("#0284C7"));
        }
        else
        {
            KpiDiffText.Text = $"Thiếu két: {diff:N0}đ";
            KpiDiffText.Foreground = new SolidColorBrush(Color.Parse("#DC2626"));
        }
    }

    private void LoadHistory()
    {
        using var db = new AppDbContext();
        var list = db.ShiftHandovers
            .Where(s => s.PropertyId == _propertyId)
            .OrderByDescending(s => s.EndTime)
            .ToList();

        HistoryGrid.ItemsSource = list.Select((s, idx) => new
        {
            Index = idx + 1,
            TimeStr = s.EndTime.ToString("HH:mm dd/MM/yyyy"),
            s.ShiftName,
            StaffPair = $"{s.HandoverStaff} → {s.ReceiverStaff}",
            OpenStr = $"{s.OpeningCash:N0}đ",
            CashRevStr = $"{s.CashRevenue:N0}đ",
            TransRevStr = $"{s.TransferRevenue:N0}đ",
            ActualStr = $"{s.ActualClosingCash:N0}đ",
            DiffStr = s.Difference == 0 ? "Khớp (0đ)" : (s.Difference > 0 ? $"+{s.Difference:N0}đ" : $"{s.Difference:N0}đ"),
            Note = string.IsNullOrEmpty(s.Note) ? "—" : s.Note
        }).ToList();
    }

    private void ConfirmHandover_Click(object? sender, RoutedEventArgs e)
    {
        decimal.TryParse(OpeningCashBox.Text, out var open);
        decimal.TryParse(ActualCashBox.Text, out var actual);
        string shiftName = (ShiftNameCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Ca ngày";
        string handover = string.IsNullOrWhiteSpace(HandoverStaffBox.Text) ? AuditService.CurrentUser : HandoverStaffBox.Text.Trim();
        string receiver = ReceiverStaffCombo.SelectedItem?.ToString() ?? "Ca tiếp theo";
        string note = (NoteBox.Text ?? "").Trim();

        var record = new ShiftHandover
        {
            PropertyId = _propertyId,
            ShiftName = shiftName,
            HandoverStaff = handover,
            ReceiverStaff = receiver,
            StartTime = _shiftStart,
            EndTime = DateTime.Now,
            StaysCount = _staysCount,
            OpeningCash = open,
            CashRevenue = _cashRev,
            TransferRevenue = _transferRev,
            CashExpenses = _cashExp,
            ActualClosingCash = actual,
            Note = note
        };

        using (var db = new AppDbContext())
        {
            db.ShiftHandovers.Add(record);
            db.SaveChanges();
        }

        AuditService.Log(
            "Giao ca lễ tân",
            $"{shiftName} ({handover} → {receiver})",
            $"Thu mặt {_cashRev:N0}đ · CK {_transferRev:N0}đ · Thực giao {actual:N0}đ (Lệch {record.Difference:N0}đ)",
            _propertyId);

        StatusMsgText.Text = $"Đã chốt {shiftName} thành công! Bàn giao {actual:N0}đ cho {receiver}.";
        _shiftStart = DateTime.Now;
        _staysCount = 0;
        _cashRev = 0;
        _transferRev = 0;
        _cashExp = 0;
        OpeningCashBox.Text = actual.ToString("0");
        KpiCashRev.Text = "0đ";
        KpiTransferRev.Text = "0đ";
        KpiCashExp.Text = "0đ";
        RecalcCash();
        LoadHistory();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}


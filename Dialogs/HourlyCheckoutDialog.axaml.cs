using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class HourlyCheckoutDialog : Window
{
    private readonly HourlyStay _stay;
    private readonly Property _prop;
    private bool _isReady;

    public string SelectedStayType { get; private set; } = "Theo giờ";
    public decimal RoomCharge { get; private set; }
    public decimal ServiceCharge { get; private set; }
    public string ServicesSummary { get; private set; } = string.Empty;
    public string PaymentMethod { get; private set; } = "Tiền mặt";
    public DateTime CheckOutTime { get; private set; } = DateTime.Now;
    public bool SetRoomCleaning => SetCleaningCheck.IsChecked == true;
    public bool PrintReceipt => PrintReceiptCheck.IsChecked == true;

    public HourlyCheckoutDialog(HourlyStay stay, Property prop)
    {
        _stay = stay;
        _prop = prop;
        InitializeComponent();
        CheckOutTime = DateTime.Now;

        string roomName = stay.Room != null ? $"P.{stay.Room.Name}" : $"#{stay.RoomId}";
        TitleText.Text = $"Trả phòng {roomName} — {stay.GuestName}";
        SubInfoText.Text = $"Vào: {stay.CheckInTime:HH:mm dd/MM}  →  Trả: {CheckOutTime:HH:mm dd/MM}";

        var elapsed = CheckOutTime - stay.CheckInTime;
        if (elapsed.TotalMinutes < 0) elapsed = TimeSpan.Zero;
        DurationBadgeText.Text = $"{(int)elapsed.TotalHours:00} giờ {elapsed.Minutes:00} phút";

        SelectedStayType = stay.StayType;
        StayTypeCombo.SelectedIndex = stay.StayType switch
        {
            "Qua đêm" => 1,
            "Theo ngày" => 2,
            _ => 0
        };

        decimal est = stay.EstimateRoomCharge(prop, CheckOutTime);
        RoomChargeBox.Text = est.ToString("0");
        ServiceChargeBox.Text = stay.ServiceCharge.ToString("0");
        ServicesSummary = stay.ServicesSummary;
        RefreshSurchargeAndServices(stay);

        _isReady = true;
        RecalcTotal();
    }

    private void RefreshSurchargeAndServices(HourlyStay source)
    {
        source.EstimateSurcharge(_prop, CheckOutTime, out string surchargeNote);
        if (!string.IsNullOrEmpty(surchargeNote))
        {
            SurchargeText.Text = $"Đã tự cộng {surchargeNote}";
            SurchargeBanner.IsVisible = true;
        }
        else
        {
            SurchargeBanner.IsVisible = false;
        }

        if (!string.IsNullOrWhiteSpace(ServicesSummary))
        {
            ServicesSummaryText.Text = $"Chi tiết đồ uống / dịch vụ: {ServicesSummary}";
            ServicesSummaryText.IsVisible = true;
        }
        else
        {
            ServicesSummaryText.IsVisible = false;
        }
    }

    private async void OrderMinibar_Click(object? sender, RoutedEventArgs e)
    {
        var dlg = new MinibarDialog(_prop.Id, _stay.Id);
        if (await dlg.ShowDialog<bool>(this))
        {
            using var db = new AppDbContext();
            var updated = db.HourlyStays.Find(_stay.Id);
            if (updated != null)
            {
                ServiceChargeBox.Text = updated.ServiceCharge.ToString("0");
                ServicesSummary = updated.ServicesSummary;
                RefreshSurchargeAndServices(updated);
                RecalcTotal();
            }
        }
    }

    private void StayType_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isReady) return;
        SelectedStayType = (StayTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Theo giờ";
        var tempStay = new HourlyStay
        {
            CheckInTime = _stay.CheckInTime,
            StayType = SelectedStayType
        };
        RoomChargeBox.Text = tempStay.EstimateRoomCharge(_prop, CheckOutTime).ToString("0");
        RefreshSurchargeAndServices(tempStay);
        RecalcTotal();
    }

    private void Recalc_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_isReady) RecalcTotal();
    }

    private void RecalcTotal()
    {
        decimal.TryParse(RoomChargeBox.Text, out var r);
        decimal.TryParse(ServiceChargeBox.Text, out var s);
        TotalAmountText.Text = $"{Math.Max(0, r) + Math.Max(0, s):N0}đ";
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        decimal.TryParse(RoomChargeBox.Text, out var r);
        decimal.TryParse(ServiceChargeBox.Text, out var s);
        RoomCharge = Math.Max(0, r);
        ServiceCharge = Math.Max(0, s);
        SelectedStayType = (StayTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? _stay.StayType;
        PaymentMethod = (PaymentMethodCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Tiền mặt";
        Close(true);
    }
}

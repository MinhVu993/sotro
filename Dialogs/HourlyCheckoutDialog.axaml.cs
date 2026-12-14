using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class HourlyCheckoutDialog : Window
{
    private readonly HourlyStay _stay;
    private readonly Property _prop;
    private bool _isReady;

    public string SelectedStayType { get; private set; } = "Theo giờ";
    public decimal RoomCharge { get; private set; }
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

        _isReady = true;
        RecalcTotal();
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
        RecalcTotal();
    }

    private void Recalc_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_isReady) RecalcTotal();
    }

    private void RecalcTotal()
    {
        decimal.TryParse(RoomChargeBox.Text, out var r);
        TotalAmountText.Text = $"{Math.Max(0, r):N0}đ";
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        decimal.TryParse(RoomChargeBox.Text, out var r);
        RoomCharge = Math.Max(0, r);
        SelectedStayType = (StayTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? _stay.StayType;
        Close(true);
    }
}

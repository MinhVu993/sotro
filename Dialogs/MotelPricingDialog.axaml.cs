using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class MotelPricingDialog : Window
{
    private bool _isReady;

    public int FirstHoursCount { get; private set; }
    public decimal FirstHoursPrice { get; private set; }
    public decimal ExtraHourPrice { get; private set; }
    public int RoundingMinutes { get; private set; }
    public decimal OvernightPrice { get; private set; }
    public decimal DailyPrice { get; private set; }
    public int OvernightCheckInHour { get; private set; }
    public int OvernightCheckOutHour { get; private set; }
    public decimal EarlyCheckInFeePerHour { get; private set; }
    public decimal LateCheckOutFeePerHour { get; private set; }

    public MotelPricingDialog(Property prop)
    {
        InitializeComponent();
        FirstHoursCountBox.Text = prop.FirstHoursCount.ToString();
        FirstHoursPriceBox.Text = prop.FirstHoursPrice.ToString("0");
        ExtraHourPriceBox.Text = prop.ExtraHourPrice.ToString("0");
        RoundingMinutesBox.Text = prop.RoundingMinutes.ToString();
        OvernightPriceBox.Text = prop.OvernightPrice.ToString("0");
        DailyPriceBox.Text = prop.DailyPrice.ToString("0");
        OvernightInBox.Text = prop.OvernightCheckInHour.ToString();
        OvernightOutBox.Text = prop.OvernightCheckOutHour.ToString();
        EarlyFeeBox.Text = prop.EarlyCheckInFeePerHour.ToString("0");
        LateFeeBox.Text = prop.LateCheckOutFeePerHour.ToString("0");

        _isReady = true;
        UpdatePreview();
    }

    private void RecalcPreview_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_isReady) UpdatePreview();
    }

    private void UpdatePreview()
    {
        int.TryParse(FirstHoursCountBox.Text, out var fhc);
        decimal.TryParse(FirstHoursPriceBox.Text, out var fhp);
        decimal.TryParse(ExtraHourPriceBox.Text, out var ehp);
        int.TryParse(RoundingMinutesBox.Text, out var rm);
        decimal.TryParse(OvernightPriceBox.Text, out var onp);
        decimal.TryParse(DailyPriceBox.Text, out var dp);
        int.TryParse(OvernightInBox.Text, out var inHr);
        int.TryParse(OvernightOutBox.Text, out var outHr);
        decimal.TryParse(LateFeeBox.Text, out var lateFee);

        if (fhc <= 0) fhc = 1;
        if (rm < 0) rm = 0;
        if (inHr <= 0) inHr = 21;
        if (outHr <= 0) outHr = 12;

        int overMin = rm + 5;
        PreviewText.Text =
            $"• Ở dưới {fhc}h{rm:00}p = {fhp:N0}đ  |  Ở {fhc}h{overMin:00}p = {(fhp + ehp):N0}đ\n" +
            $"• Qua đêm ({inHr}h → {outHr}h) = {onp:N0}đ (trả sau {outHr}h phụ thu +{lateFee:N0}đ/giờ)  |  Ngày 24h = {dp:N0}đ";
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        FirstHoursCount = int.TryParse(FirstHoursCountBox.Text, out var fhc) && fhc > 0 ? fhc : 2;
        FirstHoursPrice = decimal.TryParse(FirstHoursPriceBox.Text, out var fhp) && fhp >= 0 ? fhp : 80000;
        ExtraHourPrice = decimal.TryParse(ExtraHourPriceBox.Text, out var ehp) && ehp >= 0 ? ehp : 20000;
        RoundingMinutes = int.TryParse(RoundingMinutesBox.Text, out var rm) && rm >= 0 ? rm : 15;
        OvernightPrice = decimal.TryParse(OvernightPriceBox.Text, out var onp) && onp >= 0 ? onp : 180000;
        DailyPrice = decimal.TryParse(DailyPriceBox.Text, out var dp) && dp >= 0 ? dp : 250000;
        OvernightCheckInHour = int.TryParse(OvernightInBox.Text, out var inH) && inH is >= 12 and <= 23 ? inH : 21;
        OvernightCheckOutHour = int.TryParse(OvernightOutBox.Text, out var outH) && outH is >= 6 and <= 18 ? outH : 12;
        EarlyCheckInFeePerHour = decimal.TryParse(EarlyFeeBox.Text, out var ef) && ef >= 0 ? ef : 20000;
        LateCheckOutFeePerHour = decimal.TryParse(LateFeeBox.Text, out var lf) && lf >= 0 ? lf : 20000;
        Close(true);
    }
}


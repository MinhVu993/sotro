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

    public MotelPricingDialog(Property prop)
    {
        InitializeComponent();
        FirstHoursCountBox.Text = prop.FirstHoursCount.ToString();
        FirstHoursPriceBox.Text = prop.FirstHoursPrice.ToString("0");
        ExtraHourPriceBox.Text = prop.ExtraHourPrice.ToString("0");
        RoundingMinutesBox.Text = prop.RoundingMinutes.ToString();
        OvernightPriceBox.Text = prop.OvernightPrice.ToString("0");
        DailyPriceBox.Text = prop.DailyPrice.ToString("0");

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

        if (fhc <= 0) fhc = 1;
        if (rm < 0) rm = 0;

        int overMin = rm + 5;
        PreviewText.Text =
            $"• Ở dưới {fhc}h{rm:00}p = {fhp:N0}đ  |  Ở {fhc}h{overMin:00}p = {(fhp + ehp):N0}đ  |  Ở {fhc + 2}h = {(fhp + 2 * ehp):N0}đ\n" +
            $"• Qua đêm = {onp:N0}đ  |  Theo ngày (24h) = {dp:N0}đ";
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
        Close(true);
    }
}


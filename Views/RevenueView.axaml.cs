using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Controls;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Views;

public partial class RevenueView : UserControl
{
    private readonly int _propertyId;
    private string _selectedYear = "2026";
    private bool _isReady;

    public RevenueView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        _isReady = true;
        LoadRevenue();
    }

    private void YearCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_isReady) return;
        if (YearCombo.SelectedItem is ComboBoxItem item && item.Content is string yr)
        {
            _selectedYear = yr;
            LoadRevenue();
        }
    }

    private void LoadRevenue()
    {
        using var db = new AppDbContext();
        var invoices = db.Invoices.Include(i => i.Room)
            .Where(i => i.PropertyId == _propertyId && i.Period.EndsWith($"/{_selectedYear}"))
            .ToList();
        var deposits = db.Rooms.Where(r => r.PropertyId == _propertyId && r.Status == RoomStatus.Occupied).Sum(r => r.Deposit);

        bool includeSvc = IncludeServicesCheck.IsChecked == true;
        decimal taxable = invoices.Sum(i => includeSvc ? i.TotalAmount : i.RoomRent);
        decimal issued = invoices.Sum(i => i.TotalAmount);
        decimal collected = invoices.Sum(i => i.PaidAmount);

        const decimal threshold = 500_000_000m;
        decimal estTax = taxable > threshold ? (taxable - threshold) * 0.10m : 0m;
        int colPct = issued > 0 ? (int)Math.Round(collected * 100m / issued) : 0;

        KpiTaxableHeader.Text = $"DOANH THU TÍNH THUẾ {_selectedYear}";
        ChartHeaderText.Text = $"Doanh thu theo tháng {_selectedYear}";
        //Todo1Text.Text = $"• Thông báo doanh thu năm {_selectedYear} với cơ quan thuế (app eTax Mobile, đăng nhập VNeID mức 2) — chậm nhất 31/01/{int.Parse(_selectedYear) + 1}.";

        KpiTaxable.Text = $"{taxable:N0}đ";
        KpiTaxableSub.Text = $"{invoices.Count} hoá đơn";
        KpiCollected.Text = $"{collected:N0}đ";
        KpiCollectedSub.Text = $"{colPct}% số đã phát hành";
        KpiDeposit.Text = $"{deposits:N0}đ";
        KpiEstTax.Text = $"{estTax:N0}đ";
        KpiEstTaxSub.Text = taxable <= threshold ? "dưới ngưỡng 500 triệu/năm" : "vượt ngưỡng 500 triệu/năm";

        // Progress bar (0 -> 1 tỷ = 100%)
        double pctOfBillion = Math.Min(1.0, (double)(taxable / 1_000_000_000m));
        //TaxProgressFill.Width = Math.Max(8, pctOfBillion * 420);

        decimal remainingTo500 = Math.Max(0, threshold - taxable);
        //ThresholdNoteText.Text = remainingTo500 > 0
        //    ? $"Còn {remainingTo500:N0}đ nữa mới tới ngưỡng 500 triệu/năm. Dưới ngưỡng: không phải nộp thuế GTGT, TNCN — chỉ cần thông báo doanh thu với cơ quan thuế."
        //    : $"Đã vượt ngưỡng 500 triệu/năm ({taxable:N0}đ). Cần kê khai và nộp thuế GTGT + TNCN theo quy định.";

        decimal monthlyAvg = taxable; // 1 active month seeded
        decimal forecastYear = monthlyAvg * 12;
        decimal forecastTax = forecastYear > threshold ? (forecastYear - threshold) * 0.10m : 0m;
        //ForecastText.Text = $"Dự báo cả năm khoảng {forecastYear:N0}đ (bình quân {monthlyAvg:N0}đ/tháng). Thuế ước tính cả năm: {forecastTax:N0}đ.";

        // Build 12 months summary + Apache ECharts arrays
        var monthLabels = new string[12];
        var chartTaxable = new double[12];
        var chartPaid = new double[12];
        var summaryRows = new List<object>();

        for (int m = 1; m <= 12; m++)
        {
            monthLabels[m - 1] = $"T{m}";
            string pKey = $"{m:D2}/{_selectedYear}";
            var mInvs = invoices.Where(i => i.Period == pKey).ToList();
            decimal mRent = mInvs.Sum(i => i.RoomRent);
            decimal mSvc = mInvs.Sum(i => i.ElectricAmount + i.OtherFees);
            decimal mTax = includeSvc ? mRent + mSvc : mRent;
            decimal mPaid = mInvs.Sum(i => i.PaidAmount);

            chartTaxable[m - 1] = (double)mTax;
            chartPaid[m - 1] = (double)mPaid;

            summaryRows.Add(new
            {
                MonthLabel = $"Tháng {m}/{_selectedYear}",
                InvoiceCountStr = mInvs.Count > 0 ? mInvs.Count.ToString() : "—",
                RentStr = $"{mRent:N0}đ",
                ServiceStr = $"{mSvc:N0}đ",
                TaxableStr = $"{mTax:N0}đ",
                PaidStr = $"{mPaid:N0}đ",
                DepositStr = m == 12 && deposits > 0 ? $"{deposits:N0}đ" : "—"
            });
        }

        // Total row "Cả năm"
        summaryRows.Add(new
        {
            MonthLabel = "Cả năm",
            InvoiceCountStr = invoices.Count.ToString(),
            RentStr = $"{invoices.Sum(i => i.RoomRent):N0}đ",
            ServiceStr = $"{invoices.Sum(i => i.ElectricAmount + i.OtherFees):N0}đ",
            TaxableStr = $"{taxable:N0}đ",
            PaidStr = $"{collected:N0}đ",
            DepositStr = $"{deposits:N0}đ"
        });
        MonthlySummaryGrid.ItemsSource = summaryRows;

        bool isDark = Application.Current?.RequestedThemeVariant == ThemeVariant.Dark;
        MonthlyEChart.Url = EChartHelper.CreateGroupedBarChartUri(
            $"rev_year_{_propertyId}_{_selectedYear}_{DateTime.Now.Ticks}.html",
            monthLabels,
            "Tính thuế", chartTaxable, "#1D4B32",
            "Đã thu", chartPaid, "#F2A829",
            isDark);

        BreakdownCountText.Text = $"{invoices.Count} dòng · phòng × người thuê";
        BreakdownGrid.ItemsSource = invoices.Select(i => new
        {
            RoomName = $"P.{i.Room?.Name}",
            i.TenantName,
            i.Period,
            RentStr = $"{i.RoomRent:N0}đ",
            ServiceStr = $"{(i.ElectricAmount + i.OtherFees):N0}đ",
            TotalStr = $"{i.TotalAmount:N0}đ",
            PaidStr = $"{i.PaidAmount:N0}đ"
        }).ToList();
    }

    private void Recalc_Changed(object? sender, RoutedEventArgs e)
    {
        if (!_isReady) return;
        LoadRevenue();
    }

    private void ExportExcel_Click(object? sender, RoutedEventArgs e)
    {
        using var db = new AppDbContext();
        var invoices = db.Invoices.Include(i => i.Room)
            .Where(i => i.PropertyId == _propertyId && i.Period.EndsWith($"/{_selectedYear}"))
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine("PHÒNG,NGƯỜI THUÊ,KỲ,TIỀN PHÒNG,PHÍ DỊCH VỤ,TỔNG,ĐÃ THU");
        foreach (var i in invoices)
        {
            sb.AppendLine($"\"P.{i.Room?.Name}\",\"{i.TenantName}\",\"{i.Period}\",{i.RoomRent},{i.ElectricAmount + i.OtherFees},{i.TotalAmount},{i.PaidAmount}");
        }

        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"SoTro_SoDoanhThu_{_selectedYear}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));

        ExportStatusText.Text = $"✓ Đã xuất: SoTro_SoDoanhThu_{_selectedYear}.csv (Desktop)";
        ExportStatusText.IsVisible = true;
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}

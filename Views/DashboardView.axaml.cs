using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Controls;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Views;

public partial class DashboardView : UserControl
{
    private readonly int _propertyId;
    private readonly Action<string> _navigate;
    private decimal _evnCost;
    private bool _evnCostOverridden;

    public DashboardView(int propertyId, Action<string> navigate)
    {
        _propertyId = propertyId;
        _navigate = navigate;
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        using var db = new AppDbContext();
        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();
        var tenants = db.Tenants.Where(t => t.PropertyId == _propertyId && !t.IsDeleted).ToList();
        var invoices = db.Invoices.Include(i => i.Room).Where(i => i.PropertyId == _propertyId).ToList();
        var contracts = db.Contracts.Where(c => c.PropertyId == _propertyId).ToList();
        var meters = db.MeterReadings.Include(m => m.Room).Where(m => m.PropertyId == _propertyId).ToList();
        var expenses = db.Expenses.Where(e => e.PropertyId == _propertyId).ToList();

        string currentPeriod = DateTime.Today.ToString("MM/yyyy");
        if (!_evnCostOverridden)
        {
            _evnCost = expenses
                .Where(e => e.Period == currentPeriod && e.Category.Contains("Điện", StringComparison.OrdinalIgnoreCase))
                .Sum(e => e.Amount);
        }

        int totalRooms = rooms.Count;
        int occupied = rooms.Count(r => r.Status == RoomStatus.Occupied);
        int vacant = rooms.Count(r => r.Status == RoomStatus.Vacant);
        int maint = rooms.Count(r => r.Status == RoomStatus.Maintenance);
        int occPct = totalRooms > 0 ? (int)Math.Round(occupied * 100.0 / totalRooms) : 0;

        decimal issued = invoices.Sum(i => i.TotalAmount);
        decimal collected = invoices.Sum(i => i.PaidAmount);
        decimal debt = invoices.Sum(i => i.RemainingAmount);
        decimal electricIssued = invoices.Where(i => i.Period == currentPeriod).Sum(i => i.ElectricAmount);
        int unpaidCount = invoices.Count(i => i.Status != InvoiceStatus.Paid);
        int electricRecorded = meters.Count(m => m.Period == currentPeriod && m.MeterType == "Electric");
        int waterRecorded = meters.Count(m => m.Period == currentPeriod && m.MeterType == "Water");
        int missingMeters = Math.Max(0, occupied - electricRecorded);
        int missingWaterMeters = Math.Max(0, occupied - waterRecorded);
        int complianceIssues = tenants.Count(t =>
            !t.TemporaryResidenceRegistered
            || (t.TempResidenceExpiry.HasValue && t.TempResidenceExpiry.Value <= DateTime.Today.AddDays(30)));

        HeroSummaryText.Text = $"{occupied}/{totalRooms} phòng đang cho thuê · công nợ {debt:N0}đ · quản lý tập trung Sổ Trọ";
        AlertMissingMeters.Text = missingMeters.ToString();
        AlertMissingWaterMeters.Text = missingWaterMeters.ToString();
        AlertPendingContracts.Text = contracts.Count(c => c.Status == "Chờ ký").ToString();
        AlertUnpaidInvoices.Text = unpaidCount.ToString();
        AlertExpiringContracts.Text = contracts.Count(c => c.Status == "Sắp hết hạn").ToString();
        AlertComplianceIssues.Text = complianceIssues.ToString();

        KpiOccupancy.Text = $"{occPct}%";
        KpiOccupancySub.Text = $"{occupied} thuê · {vacant} trống · {maint} bảo trì";
        KpiTenants.Text = tenants.Sum(t => t.OccupantsCount).ToString();
        KpiCollected.Text = $"{collected:N0}đ";
        KpiIssuedSub.Text = $"trên {issued:N0}đ phát hành";
        KpiDebt.Text = $"{debt:N0}đ";
        KpiDebtSub.Text = $"{unpaidCount} hoá đơn chưa thu đủ";

        var currentElecMeters = meters.Where(m => m.Period == currentPeriod && m.MeterType == "Electric").ToList();
        int totalKwh = currentElecMeters.Sum(m => m.Consumption);
        int avgKwh = currentElecMeters.Any() ? totalKwh / currentElecMeters.Count : 0;
        ChipTotalKwh.Text = $"Kỳ {currentPeriod}: {totalKwh:N0} kWh";
        ChipAvgKwh.Text = $"TB/phòng {avgKwh:N0} kWh";
        ChipRecordedRooms.Text = $"{electricRecorded}/{totalRooms} phòng đã ghi";

        int elecShare = issued > 0 ? (int)Math.Round(invoices.Sum(i => i.ElectricAmount) * 100m / issued) : 0;
        ElectricFooterNote.Text = $"Kỳ {currentPeriod}: điện chiếm {elecShare}% tổng hoá đơn ({electricIssued:N0}đ thu khách vs {_evnCost:N0}đ EVN).";

        // 6-Month Apache ECharts aggregated directly from database records
        var monthDates = Enumerable.Range(0, 6)
            .Select(offset => new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-5 + offset))
            .ToArray();
        string[] months = monthDates.Select(d => $"T{d.Month}/{d.Year}").ToArray();
        string[] shortMonths = monthDates.Select(d => $"T{d.Month}").ToArray();
        string[] periodKeys = monthDates.Select(d => d.ToString("MM/yyyy")).ToArray();
        bool isDark = Application.Current?.RequestedThemeVariant == ThemeVariant.Dark;

        var elecIssuedArr = periodKeys.Select(pk => (double)invoices.Where(i => i.Period == pk).Sum(i => i.ElectricAmount)).ToArray();
        var elecEvnArr = periodKeys.Select(pk => (double)expenses
            .Where(e => e.Period == pk && e.Category.Contains("Điện", StringComparison.OrdinalIgnoreCase))
            .Sum(e => e.Amount)).ToArray();
        ElectricEChart.Url = EChartHelper.CreateGroupedBarChartUri(
            $"elec_{_propertyId}_{DateTime.Now.Ticks}.html",
            months,
            "Phát hành (thu khách)", elecIssuedArr, "#1D4B32",
            "Chi phí điện EVN", elecEvnArr, "#F2A829",
            isDark);

        var kwhArr = periodKeys.Select(pk => (double)meters
            .Where(m => m.Period == pk && m.MeterType == "Electric")
            .Sum(m => m.Consumption)).ToArray();
        KwhEChart.Url = EChartHelper.CreateLineChartUri(
            $"kwh_{_propertyId}_{DateTime.Now.Ticks}.html",
            shortMonths,
            "Điện tiêu thụ (kWh)", kwhArr, "#F2A829",
            isDark);

        var revIssuedArr = periodKeys.Select(pk => (double)invoices.Where(i => i.Period == pk).Sum(i => i.TotalAmount)).ToArray();
        var revPaidArr = periodKeys.Select(pk => (double)invoices.Where(i => i.Period == pk).Sum(i => i.PaidAmount)).ToArray();
        RevenueEChart.Url = EChartHelper.CreateGroupedBarChartUri(
            $"rev_{_propertyId}_{DateTime.Now.Ticks}.html",
            months,
            "Phát hành", revIssuedArr, "#1D4B32",
            "Đã thu", revPaidArr, "#F2A829",
            isDark);

        // Top Consumption
        int maxKwh = Math.Max(1, meters.Any() ? meters.Max(m => m.Consumption) : 1);
        TopElectricList.ItemsSource = meters
            .OrderByDescending(m => m.Consumption)
            .Take(5)
            .Select(m => new
            {
                RoomName = $"Phòng {m.Room?.Name}",
                KwhLabel = $"{m.Consumption} kWh",
                BarWidth = Math.Max(12, m.Consumption * 210.0 / maxKwh)
            }).ToList();

        // 6 Tracking Metrics
        int colRate = issued > 0 ? (int)Math.Round(collected * 100m / issued) : 0;
        MetricCollectionRate.Text = $"{colRate}%";
        MetricRevPerRoom.Text = occupied > 0 ? $"{(issued / occupied):N0}đ" : "0đ";
        MetricDepositHeld.Text = $"{rooms.Where(r => r.Status == RoomStatus.Occupied).Sum(r => r.Deposit):N0}đ";
        MetricVacancyLoss.Text = $"{rooms.Where(r => r.Status == RoomStatus.Vacant).Sum(r => r.MonthlyRent):N0}đ";

        // Cần thu
        var unpaid = invoices.Where(i => i.RemainingAmount > 0).ToList();
        NoDebtText.IsVisible = !unpaid.Any();
        UnpaidListControl.ItemsSource = unpaid.Take(4).Select(i => new
        {
            Title = $"Phòng {i.Room?.Name} · {i.TenantName}",
            Sub = $"Hạn {i.DueDate:dd/MM/yyyy} · {i.StatusLabel}",
            DebtStr = $"{i.RemainingAmount:N0}đ"
        }).ToList();

        // Hợp đồng sắp hết hạn
        var expiring = contracts.Where(c => c.Status == "Sắp hết hạn" || c.Status == "Chờ ký").ToList();
        NoExpiringText.IsVisible = !expiring.Any();
        ExpiringContractsControl.ItemsSource = expiring.Take(4).Select(c => new
        {
            Title = $"{c.Code} · Phòng {c.RoomName}",
            Sub = $"{c.TenantName} · Hết hạn {c.EndDate:dd/MM/yyyy}",
            c.Status
        }).ToList();

        // Kỳ này
        PeriodIssuedText.Text = $"{issued:N0}đ";
        PeriodPaidText.Text = $"{collected:N0}đ";
        PeriodMissingMetersText.Text = missingMeters.ToString();
    }

    private void EvnBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (!EvnInputBox.IsVisible)
        {
            EvnInputBox.Text = _evnCost.ToString("0");
            EvnInputBox.IsVisible = true;
            EvnBtn.Content = "✓ Lưu EVN";
            EvnInputBox.Focus();
            return;
        }

        if (decimal.TryParse(EvnInputBox.Text, out var val) && val >= 0)
        {
            _evnCost = val;
            _evnCostOverridden = true;
        }

        EvnInputBox.IsVisible = false;
        EvnBtn.Content = "⚡ Nhập tiền EVN";
        LoadData();
    }

    private void GoMeters_Click(object? sender, RoutedEventArgs e) => _navigate("Meters");
    private void GoInvoices_Click(object? sender, RoutedEventArgs e) => _navigate("Invoices");
    private void GoContracts_Click(object? sender, RoutedEventArgs e) => _navigate("Contracts");
    private void GoCompliance_Click(object? sender, RoutedEventArgs e) => _navigate("Compliance");
}

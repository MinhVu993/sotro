using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class TenantPaymentHistoryDialog : Window
{
    private readonly int _propertyId;
    private readonly Tenant _tenant;
    private readonly List<ParsedInvoice> _allInvoices = new();
    private bool _isReady;

    private record ParsedInvoice(
        Invoice Invoice,
        int Year,
        int Month,
        string RoomName);

    public TenantPaymentHistoryDialog(int propertyId, Tenant tenant)
    {
        _propertyId = propertyId;
        _tenant = tenant;
        InitializeComponent();

        Title = $"Thống kê thanh toán — {tenant.FullName}";
        TenantTitleText.Text = $"Thống kê thanh toán: {tenant.FullName}";
        string roomInfo = tenant.Room != null ? $"Phòng P.{tenant.Room.Name}" : "Chưa gắn phòng";
        string phoneInfo = string.IsNullOrEmpty(tenant.Phone) ? "—" : tenant.Phone;
        TenantSubText.Text = $"{roomInfo}  ·  SĐT: {phoneInfo}  ·  Ngày vào ở: {tenant.MoveInDate:dd/MM/yyyy}  ·  Trạng thái: {tenant.Status}";

        LoadData();
        _isReady = true;
        RefreshView();
    }

    private void LoadData()
    {
        using var db = new AppDbContext();
        string targetName = _tenant.FullName.Trim().ToLower();

        var invoices = db.Invoices
            .Include(i => i.Room)
            .Where(i => i.PropertyId == _propertyId)
            .ToList()
            .Where(i => i.TenantName.Trim().ToLower() == targetName)
            .ToList();

        _allInvoices.Clear();
        foreach (var inv in invoices)
        {
            var (y, m) = ParsePeriod(inv.Period, inv.DueDate);
            string rName = inv.Room != null ? $"P.{inv.Room.Name}" : "—";
            _allInvoices.Add(new ParsedInvoice(inv, y, m, rName));
        }

        var years = _allInvoices.Select(x => x.Year).Distinct().OrderByDescending(y => y).ToList();
        var items = new List<string> { "Tất cả các năm" };
        items.AddRange(years.Select(y => $"Năm {y}"));
        YearFilterCombo.ItemsSource = items;
        YearFilterCombo.SelectedIndex = 0;
    }

    private static (int Year, int Month) ParsePeriod(string period, DateTime fallback)
    {
        if (!string.IsNullOrWhiteSpace(period))
        {
            var parts = period.Split('/', '-');
            if (parts.Length == 2 && int.TryParse(parts[0], out int m) && int.TryParse(parts[1], out int y))
            {
                if (m is >= 1 and <= 12 && y >= 2000) return (y, m);
            }
        }
        return (fallback.Year, fallback.Month);
    }

    private int? GetSelectedYear()
    {
        if (YearFilterCombo.SelectedItem is string s && s.StartsWith("Năm ") && int.TryParse(s[4..], out int y))
            return y;
        return null;
    }

    private void YearFilter_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_isReady) RefreshView();
    }

    private void RefreshView()
    {
        int? filterYear = GetSelectedYear();
        var filtered = filterYear.HasValue
            ? _allInvoices.Where(x => x.Year == filterYear.Value).ToList()
            : _allInvoices.ToList();

        filtered = filtered.OrderByDescending(x => x.Year).ThenByDescending(x => x.Month).ToList();

        // 1. KPIs
        decimal totalDue = filtered.Sum(x => x.Invoice.TotalAmount);
        decimal totalPaid = filtered.Sum(x => x.Invoice.PaidAmount);
        decimal totalRem = filtered.Sum(x => x.Invoice.RemainingAmount);
        int unpaidCount = filtered.Count(x => x.Invoice.RemainingAmount > 0);
        int yearCount = filtered.Select(x => x.Year).Distinct().Count();
        double paidPct = totalDue > 0 ? (double)(totalPaid / totalDue * 100m) : 0;

        KpiMonths.Text = $"{filtered.Count} tháng";
        KpiMonthsSub.Text = filterYear.HasValue ? $"Trong năm {filterYear.Value}" : $"Trên {yearCount} năm";
        KpiTotal.Text = $"{totalDue:N0}đ";
        KpiPaid.Text = $"{totalPaid:N0}đ";
        KpiPaidSub.Text = $"{paidPct:0.#}% tổng phải đóng";
        KpiRemaining.Text = $"{totalRem:N0}đ";
        KpiRemaining.Foreground = totalRem > 0
            ? new SolidColorBrush(Color.Parse("#BE123C"))
            : new SolidColorBrush(Color.Parse("#1D4B32"));
        KpiRemainingSub.Text = unpaidCount > 0 ? $"{unpaidCount} kỳ chưa đóng đủ" : "Đã thanh toán đủ";

        // 2. Yearly Summary
        var yearlyRows = filtered
            .GroupBy(x => x.Year)
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                decimal rent = g.Sum(x => x.Invoice.RoomRent);
                decimal svc = g.Sum(x => x.Invoice.ElectricAmount + x.Invoice.OtherFees);
                decimal tot = g.Sum(x => x.Invoice.TotalAmount);
                decimal paid = g.Sum(x => x.Invoice.PaidAmount);
                decimal rem = g.Sum(x => x.Invoice.RemainingAmount);
                return new
                {
                    YearLabel = $"Năm {g.Key}",
                    MonthsLabel = $"{g.Count()} tháng",
                    RentStr = $"{rent:N0}đ",
                    ServiceStr = $"{svc:N0}đ",
                    TotalStr = $"{tot:N0}đ",
                    PaidStr = $"{paid:N0}đ",
                    RemainingStr = $"{rem:N0}đ"
                };
            }).ToList();

        if (yearlyRows.Count > 1)
        {
            decimal rent = filtered.Sum(x => x.Invoice.RoomRent);
            decimal svc = filtered.Sum(x => x.Invoice.ElectricAmount + x.Invoice.OtherFees);
            yearlyRows.Add(new
            {
                YearLabel = "TỔNG CỘNG",
                MonthsLabel = $"{filtered.Count} tháng",
                RentStr = $"{rent:N0}đ",
                ServiceStr = $"{svc:N0}đ",
                TotalStr = $"{totalDue:N0}đ",
                PaidStr = $"{totalPaid:N0}đ",
                RemainingStr = $"{totalRem:N0}đ"
            });
        }
        YearlyGrid.ItemsSource = yearlyRows;

        // 3. Monthly Detail
        MonthlyCountText.Text = $"{filtered.Count} hoá đơn";
        MonthlyGrid.ItemsSource = filtered.Select(x => new
        {
            x.Invoice.Period,
            x.RoomName,
            RentStr = $"{x.Invoice.RoomRent:N0}đ",
            ElectricStr = $"{x.Invoice.ElectricAmount:N0}đ",
            OtherStr = $"{x.Invoice.OtherFees:N0}đ",
            TotalStr = $"{x.Invoice.TotalAmount:N0}đ",
            PaidStr = $"{x.Invoice.PaidAmount:N0}đ",
            RemainingStr = $"{x.Invoice.RemainingAmount:N0}đ",
            x.Invoice.StatusLabel
        }).ToList();
    }

    private async void ExportCsv_Click(object? sender, RoutedEventArgs e)
    {
        int? filterYear = GetSelectedYear();
        string suffix = filterYear.HasValue ? filterYear.Value.ToString() : "TatCaNam";
        string safeName = string.Concat(_tenant.FullName.Where(c => char.IsLetterOrDigit(c) || c == '_'));
        if (string.IsNullOrEmpty(safeName)) safeName = "KhachThue";

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Xuất lịch sử thanh toán ra Excel (CSV)",
            SuggestedFileName = $"ThongKe_{safeName}_{suffix}.csv",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("Excel CSV") { Patterns = new[] { "*.csv" } }
            }
        });
        if (file == null) return;

        var filtered = (filterYear.HasValue
                ? _allInvoices.Where(x => x.Year == filterYear.Value)
                : _allInvoices)
            .OrderByDescending(x => x.Year)
            .ThenByDescending(x => x.Month)
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"THỐNG KÊ THANH TOÁN NGƯỜI THUÊ: {_tenant.FullName}");
        sb.AppendLine($"Phòng,{(_tenant.Room != null ? "P." + _tenant.Room.Name : "")},SĐT,{_tenant.Phone},Ngày vào,{_tenant.MoveInDate:dd/MM/yyyy}");
        sb.AppendLine();
        sb.AppendLine("Kỳ (Tháng/Năm),Phòng,Tiền phòng,Tiền điện,Phí khác,Phải thanh toán,Đã thanh toán,Còn nợ,Trạng thái");
        foreach (var x in filtered)
        {
            var inv = x.Invoice;
            sb.AppendLine($"{inv.Period},{x.RoomName},{inv.RoomRent:0},{inv.ElectricAmount:0},{inv.OtherFees:0},{inv.TotalAmount:0},{inv.PaidAmount:0},{inv.RemainingAmount:0},{inv.StatusLabel}");
        }
        sb.AppendLine($"TỔNG CỘNG,,{filtered.Sum(x => x.Invoice.RoomRent):0},{filtered.Sum(x => x.Invoice.ElectricAmount):0},{filtered.Sum(x => x.Invoice.OtherFees):0},{filtered.Sum(x => x.Invoice.TotalAmount):0},{filtered.Sum(x => x.Invoice.PaidAmount):0},{filtered.Sum(x => x.Invoice.RemainingAmount):0},");

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
        await writer.WriteAsync(sb.ToString());

        StatusText.Text = $"✓ Đã xuất file: {file.Name}";
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}

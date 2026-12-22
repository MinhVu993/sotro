using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class BankReconcileDialog : Window
{
    private sealed record MatchCandidate(
        int Index,
        int InvoiceId,
        string InvoiceCode,
        string RoomName,
        string TenantName,
        decimal RemainingBefore,
        decimal ReceivedAmount,
        string DebtStr,
        string ReceivedStr,
        string NewStatus,
        string RawLine);

    private readonly int _propertyId;
    private readonly List<MatchCandidate> _matches = new();
    public int ReconciledCount { get; private set; }

    public BankReconcileDialog(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
    }

    private async void ImportFile_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn file sao kê ngân hàng (.csv / .txt)",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Sao kê CSV / TXT") { Patterns = new[] { "*.csv", "*.txt" } },
                FilePickerFileTypes.All
            }
        });
        if (files.Count == 0) return;
        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

        StatementInputBox.Text = await File.ReadAllTextAsync(path);
        RunMatching();
    }

    private void Analyze_Click(object? sender, RoutedEventArgs e) => RunMatching();

    private void RunMatching()
    {
        _matches.Clear();
        string raw = StatementInputBox.Text ?? "";
        var lines = raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        using var db = new AppDbContext();
        var openInvoices = db.Invoices.Include(i => i.Room)
            .Where(i => i.PropertyId == _propertyId && i.Status != InvoiceStatus.Paid)
            .OrderBy(i => i.DueDate)
            .ToList();

        var usedIds = new HashSet<int>();
        int idx = 1;

        foreach (var line in lines)
        {
            string trimmed = line.Trim();
            if (trimmed.Length < 6) continue;

            decimal amount = ExtractTransferAmount(trimmed);
            if (amount < 10000) continue;

            Invoice? matched = null;

            // 1. Ưu tiên khớp theo mã hoá đơn HD0012 / HD-0012
            var hdMatch = Regex.Match(trimmed, @"HD[-_]?0*(\d+)", RegexOptions.IgnoreCase);
            if (hdMatch.Success && int.TryParse(hdMatch.Groups[1].Value, out var invId))
            {
                matched = openInvoices.FirstOrDefault(i => i.Id == invId && !usedIds.Contains(i.Id));
            }

            // 2. Khớp theo mã phòng P102 / P.102 / PHONG 102
            if (matched == null)
            {
                foreach (var inv in openInvoices.Where(i => !usedIds.Contains(i.Id) && i.Room != null))
                {
                    string rName = Regex.Escape(inv.Room!.Name);
                    if (Regex.IsMatch(trimmed, $@"\b(P\.?\s*{rName}|PHONG\s*{rName}|PHÒNG\s*{rName})\b", RegexOptions.IgnoreCase))
                    {
                        matched = inv;
                        break;
                    }
                }
            }

            // 3. Nếu chưa có mã phòng nhưng số tiền khớp chính xác 100% duy nhất 1 hoá đơn đang nợ
            if (matched == null)
            {
                var exactAmountList = openInvoices.Where(i => !usedIds.Contains(i.Id) && i.RemainingAmount == amount).ToList();
                if (exactAmountList.Count == 1)
                    matched = exactAmountList[0];
            }

            if (matched != null)
            {
                usedIds.Add(matched.Id);
                string newStatus = amount >= matched.RemainingAmount ? "Đã thu đủ" : "Thu một phần";
                _matches.Add(new MatchCandidate(
                    idx++,
                    matched.Id,
                    $"#HD-{matched.Id:D4}",
                    $"P.{matched.Room?.Name}",
                    matched.TenantName,
                    matched.RemainingAmount,
                    amount,
                    $"{matched.RemainingAmount:N0}đ",
                    $"+{amount:N0}đ",
                    newStatus,
                    trimmed.Length > 75 ? trimmed[..75] + "..." : trimmed));
            }
        }

        MatchedGrid.ItemsSource = _matches.ToList();
        MatchHeaderLabel.Text = $"Kết quả phân tích: Khớp tự động {_matches.Count} hoá đơn từ {lines.Length} dòng sao kê";
        StatusText.Text = _matches.Count > 0
            ? $"Tìm thấy {_matches.Count} khoản thanh toán hợp lệ sẵn sàng gạch nợ."
            : "Không tìm thấy dòng sao kê nào khớp với các hoá đơn đang còn nợ.";
    }

    private static decimal ExtractTransferAmount(string line)
    {
        // Tìm các con số dạng +4,210,000 hoặc 4.210.000 hoặc 4210000 (>= 5 chữ số)
        var matches = Regex.Matches(line, @"\+?\b\d{1,3}(?:[.,]\d{3})+\b|\+?\b\d{5,9}\b");
        decimal best = 0;
        foreach (Match m in matches)
        {
            string digits = Regex.Replace(m.Value, @"[^\d]", "");
            // Bỏ qua chuỗi giống ngày yyyymmdd hoặc số tài khoản quá dài (> 9 chữ số)
            if (digits.Length is < 5 or > 9) continue;
            if (decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var val))
            {
                // Ưu tiên số chia hết cho 1,000đ
                if (val % 1000 == 0 && val > best)
                    best = val;
            }
        }
        return best;
    }

    private void ApplyReconcile_Click(object? sender, RoutedEventArgs e)
    {
        if (_matches.Count == 0) return;

        using var db = new AppDbContext();
        using var tx = db.Database.BeginTransaction();
        int count = 0;
        decimal totalApplied = 0;

        foreach (var m in _matches)
        {
            var inv = db.Invoices.Include(i => i.Room).FirstOrDefault(i => i.Id == m.InvoiceId);
            if (inv == null || inv.Status == InvoiceStatus.Cancelled) continue;

            decimal add = Math.Min(inv.RemainingAmount, m.ReceivedAmount);
            if (add <= 0) continue;

            inv.PaidAmount += add;
            inv.Status = inv.PaidAmount >= inv.TotalAmount ? InvoiceStatus.Paid : InvoiceStatus.Partial;
            db.Payments.Add(new Payment
            {
                PropertyId = _propertyId,
                InvoiceId = inv.Id,
                Amount = add,
                PaidAt = DateTime.Now,
                Method = "Chuyển khoản (Đối soát)",
                Note = m.RawLine,
                RecordedBy = AuditService.CurrentUser
            });
            count++;
            totalApplied += add;
        }

        db.SaveChanges();
        tx.Commit();
        ReconciledCount = count;
        AuditService.Log("Đối soát sao kê tự động", $"{count} hoá đơn", $"Gạch nợ tự động tổng cộng {totalApplied:N0}đ", _propertyId);
        Close(true);
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close(ReconciledCount > 0);
}


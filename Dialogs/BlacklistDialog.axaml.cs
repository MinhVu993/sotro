using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class BlacklistDialog : Window
{
    public BlacklistDialog()
    {
        InitializeComponent();
        LoadList();
    }

    private void LoadList()
    {
        using var db = new AppDbContext();
        var items = db.BlacklistedGuests
            .OrderByDescending(b => b.CreatedAt)
            .ToList();

        BlacklistGrid.ItemsSource = items.Select((b, idx) => new
        {
            Index = idx + 1,
            b.Id,
            b.FullName,
            IdCardNumber = string.IsNullOrEmpty(b.IdCardNumber) ? "—" : b.IdCardNumber,
            Phone = string.IsNullOrEmpty(b.Phone) ? "—" : b.Phone,
            b.Severity,
            b.Reason,
            DateStr = b.CreatedAt.ToString("dd/MM/yyyy")
        }).ToList();
    }

    private void Add_Click(object? sender, RoutedEventArgs e)
    {
        string name = (FullNameBox.Text ?? "").Trim();
        string cccd = (IdCardBox.Text ?? "").Trim();
        string phone = (PhoneBox.Text ?? "").Trim();
        string reason = (ReasonBox.Text ?? "").Trim();
        string severity = (SeverityCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Cấm thuê";

        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(cccd))
        {
            StatusMsgText.Text = "Vui lòng nhập ít nhất Họ tên hoặc Số CCCD.";
            return;
        }

        using var db = new AppDbContext();
        db.BlacklistedGuests.Add(new BlacklistedGuest
        {
            FullName = string.IsNullOrEmpty(name) ? "Khách vi phạm" : name,
            IdCardNumber = cccd,
            Phone = phone,
            Reason = string.IsNullOrEmpty(reason) ? "Vi phạm quy định cơ sở" : reason,
            Severity = severity,
            CreatedAt = DateTime.Now,
            CreatedBy = AuditService.CurrentUser
        });
        db.SaveChanges();

        AuditService.Log("Thêm Danh sách đen", $"{name} ({AuditService.MaskIdCard(cccd)})", $"{severity}: {reason}");
        FullNameBox.Text = "";
        IdCardBox.Text = "";
        PhoneBox.Text = "";
        ReasonBox.Text = "";
        StatusMsgText.Text = $"Đã thêm {name} vào Danh sách đen.";
        LoadList();
    }

    private void Remove_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var item = db.BlacklistedGuests.Find(id);
        if (item == null) return;

        AuditService.Log("Gỡ khỏi Danh sách đen", $"{item.FullName} ({AuditService.MaskIdCard(item.IdCardNumber)})", "Xoá khỏi danh sách cảnh báo");
        db.BlacklistedGuests.Remove(item);
        db.SaveChanges();
        StatusMsgText.Text = $"Đã gỡ {item.FullName} khỏi Danh sách đen.";
        LoadList();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}


using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class OperationsView : UserControl
{
    private readonly int _propertyId;

    public OperationsView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        BookDatePicker.SelectedDate = DateTime.Today.AddDays(7);
        LoadAll();
    }

    private void LoadAll()
    {
        using var db = new AppDbContext();
        var maint = db.MaintenanceTickets
            .Where(m => m.PropertyId == _propertyId)
            .OrderByDescending(m => m.Id)
            .ToList();

        MaintGrid.ItemsSource = maint.Select((m, idx) => new
        {
            Index = idx + 1,
            m.Id,
            DateStr = m.CreatedAt.ToString("dd/MM/yyyy"),
            RoomName = $"P.{m.RoomName}",
            m.Title,
            CostStr = $"{m.Cost:N0}đ",
            m.PaidBy,
            m.Status
        }).ToList();

        var bookings = db.RoomBookings
            .Where(b => b.PropertyId == _propertyId)
            .OrderByDescending(b => b.Id)
            .ToList();

        BookingGrid.ItemsSource = bookings.Select((b, idx) => new
        {
            Index = idx + 1,
            b.Id,
            RoomName = $"P.{b.RoomName}",
            b.CustomerName,
            Phone = string.IsNullOrEmpty(b.Phone) ? "—" : b.Phone,
            DepositStr = $"{b.DepositAmount:N0}đ",
            MoveInStr = b.ExpectedMoveIn.ToString("dd/MM/yyyy"),
            b.Status
        }).ToList();
    }

    private void ShowMaint_Click(object? sender, RoutedEventArgs e)
    {
        MaintPanel.IsVisible = true;
        BookingPanel.IsVisible = false;
        TabMaintBtn.Classes.Set("dark-pill", true);
        TabMaintBtn.Classes.Set("ghost", false);
        TabBookBtn.Classes.Set("dark-pill", false);
        TabBookBtn.Classes.Set("ghost", true);
    }

    private void ShowBooking_Click(object? sender, RoutedEventArgs e)
    {
        MaintPanel.IsVisible = false;
        BookingPanel.IsVisible = true;
        TabMaintBtn.Classes.Set("dark-pill", false);
        TabMaintBtn.Classes.Set("ghost", true);
        TabBookBtn.Classes.Set("dark-pill", true);
        TabBookBtn.Classes.Set("ghost", false);
    }

    private void AddMaint_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageOperations, _propertyId)) return;
        MaintErrorText.IsVisible = false;
        var room = (MaintRoomBox.Text ?? "").Trim();
        var title = (MaintTitleBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(title))
        {
            MaintErrorText.Text = "Vui lòng nhập đầy đủ số phòng và nội dung sự cố.";
            MaintErrorText.IsVisible = true;
            if (string.IsNullOrWhiteSpace(room)) MaintRoomBox.Focus();
            else MaintTitleBox.Focus();
            return;
        }

        decimal.TryParse(MaintCostBox.Text, out var cost);
        string paidBy = (MaintPaidByCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Chủ nhà";

        using var db = new AppDbContext();
        db.MaintenanceTickets.Add(new MaintenanceTicket
        {
            PropertyId = _propertyId,
            RoomName = room,
            Title = title,
            Cost = Math.Max(0, cost),
            PaidBy = paidBy,
            Status = "Đang xử lý",
            CreatedAt = DateTime.Today
        });
        db.SaveChanges();
        AuditService.Log("Ghi nhận phiếu sửa chữa", $"P.{room}", $"{title} · {cost:N0}đ ({paidBy})", _propertyId);

        MaintRoomBox.Text = "";
        MaintTitleBox.Text = "";
        MaintCostBox.Text = "";
        LoadAll();
    }

    private void CompleteMaint_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageOperations, _propertyId)) return;
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var m = db.MaintenanceTickets.Find(id);
        if (m == null) return;
        m.Status = "Hoàn thành";
        db.SaveChanges();
        LoadAll();
    }

    private async void DeleteMaint_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageOperations, _propertyId)) return;
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        var confirm = new ConfirmDialog("Xoá phiếu sửa chữa", "Bạn có chắc chắn muốn xoá phiếu bảo trì này?");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        using var db = new AppDbContext();
        var m = db.MaintenanceTickets.Find(id);
        if (m != null) { db.MaintenanceTickets.Remove(m); db.SaveChanges(); LoadAll(); }
    }

    private void AddBooking_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageOperations, _propertyId)) return;
        BookErrorText.IsVisible = false;
        var room = (BookRoomBox.Text ?? "").Trim();
        var name = (BookNameBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(name))
        {
            BookErrorText.Text = "Vui lòng nhập tên phòng và tên khách đặt cọc.";
            BookErrorText.IsVisible = true;
            if (string.IsNullOrWhiteSpace(room)) BookRoomBox.Focus();
            else BookNameBox.Focus();
            return;
        }

        using var db = new AppDbContext();
        var targetRoom = db.Rooms.FirstOrDefault(r => r.PropertyId == _propertyId && r.Name.ToLower() == room.ToLower());
        if (targetRoom == null)
        {
            BookErrorText.Text = $"Không tìm thấy phòng '{room}' trong cơ sở hiện tại.";
            BookErrorText.IsVisible = true;
            BookRoomBox.Focus();
            return;
        }
        if (targetRoom.Status == RoomStatus.Maintenance || targetRoom.Status == RoomStatus.Occupied)
        {
            BookErrorText.Text = $"Phòng {targetRoom.Name} đang ở trạng thái '{targetRoom.StatusLabel}', không thể đặt cọc giữ chỗ.";
            BookErrorText.IsVisible = true;
            BookRoomBox.Focus();
            return;
        }

        decimal.TryParse(BookDepositBox.Text, out var dep);
        db.RoomBookings.Add(new RoomBooking
        {
            PropertyId = _propertyId,
            RoomName = targetRoom.Name,
            CustomerName = name,
            Phone = (BookPhoneBox.Text ?? "").Trim(),
            DepositAmount = Math.Max(0, dep),
            ExpectedMoveIn = BookDatePicker.SelectedDate ?? DateTime.Today.AddDays(7),
            Status = "Đang giữ chỗ"
        });
        db.SaveChanges();
        AuditService.Log("Ghi nhận đặt cọc giữ phòng", $"P.{targetRoom.Name}", $"Khách {name} · Cọc {dep:N0}đ", _propertyId);

        BookRoomBox.Text = "";
        BookNameBox.Text = "";
        BookPhoneBox.Text = "";
        LoadAll();
    }

    private void MarkBookedDone_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var b = db.RoomBookings.Find(id);
        if (b == null) return;
        b.Status = "Đã nhận phòng";
        db.SaveChanges();
        LoadAll();
    }

    private async void DeleteBooking_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        var confirm = new ConfirmDialog("Xoá cọc giữ phòng", "Bạn có chắc chắn muốn xoá thông tin cọc giữ phòng này?");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        using var db = new AppDbContext();
        var b = db.RoomBookings.Find(id);
        if (b != null) { db.RoomBookings.Remove(b); db.SaveChanges(); LoadAll(); }
    }
}

using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class TenantsView : UserControl
{
    private readonly int _propertyId;

    public TenantsView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        LoadTenants();
    }

    private void LoadTenants()
    {
        using var db = new AppDbContext();
        bool showDeleted = ShowDeletedCheck.IsChecked == true;
        var keyword = (SearchBox.Text ?? "").Trim().ToLower();

        TenantsGrid.ItemsSource = db.Tenants.Include(t => t.Room)
            .Where(t => t.PropertyId == _propertyId && t.IsDeleted == showDeleted)
            .ToList()
            .Where(t => string.IsNullOrEmpty(keyword)
                        || t.FullName.ToLower().Contains(keyword)
                        || t.Phone.Contains(keyword)
                        || t.IdCardNumber.Contains(keyword)
                        || t.LicensePlates.ToLower().Contains(keyword)
                        || (t.Room?.Name.ToLower().Contains(keyword) ?? false))
            .Select((t, idx) =>
            {
                bool expiring = t.TemporaryResidenceRegistered && t.TempResidenceExpiry.HasValue && t.TempResidenceExpiry.Value <= DateTime.Today.AddDays(30);
                string tempLabel = !t.TemporaryResidenceRegistered
                    ? "⚠️ Chưa khai báo"
                    : expiring
                        ? $"⏰ Hết {t.TempResidenceExpiry:dd/MM/yy}"
                        : "✓ Đã khai báo";
                var tempColor = !t.TemporaryResidenceRegistered
                    ? new SolidColorBrush(Color.Parse("#BE123C"))
                    : expiring
                        ? new SolidColorBrush(Color.Parse("#C2410C"))
                        : new SolidColorBrush(Color.Parse("#1D4B32"));

                return new
                {
                    Index = idx + 1,
                    t.Id,
                    t.FullName,
                    RoomName = t.Room != null ? $"P.{t.Room.Name}" : "—",
                    Phone = string.IsNullOrEmpty(t.Phone) ? "—" : t.Phone,
                    IdCardNumber = string.IsNullOrEmpty(t.IdCardNumber) ? "—" : t.IdCardNumber,
                    LicensePlates = string.IsNullOrEmpty(t.LicensePlates) ? "—" : t.LicensePlates,
                    EmergencyContact = string.IsNullOrEmpty(t.EmergencyContact) ? "—" : t.EmergencyContact,
                    PermanentAddress = string.IsNullOrEmpty(t.PermanentAddress) ? "—" : t.PermanentAddress,
                    OccupantsLabel = $"👥 {t.OccupantsCount}",
                    MoveInDateStr = t.MoveInDate.ToString("dd/MM/yyyy"),
                    TempResLabel = tempLabel,
                    TempResFg = tempColor,
                    t.Status
                };
            }).ToList();
    }

    private void SearchBox_TextChanged(object? sender, TextChangedEventArgs e) => LoadTenants();
    private void ShowDeleted_Changed(object? sender, RoutedEventArgs e) => LoadTenants();

    private async void AddTenant_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageTenants, _propertyId)) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();

        var dlg = new AddTenantDialog(rooms);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        if (dlg.SelectedRoomId.HasValue)
        {
            var selectedRoom = db.Rooms.Find(dlg.SelectedRoomId.Value);
            if (selectedRoom != null) selectedRoom.Status = RoomStatus.Occupied;

            if (dlg.InitialElectricReading.HasValue)
            {
                db.MeterReadings.Add(new MeterReading
                {
                    PropertyId = _propertyId,
                    RoomId = dlg.SelectedRoomId.Value,
                    Period = dlg.MoveInDate.ToString("MM/yyyy"),
                    PreviousReading = dlg.InitialElectricReading.Value,
                    CurrentReading = dlg.InitialElectricReading.Value,
                    Status = "Đã lưu",
                    WarningNote = "Chỉ số mốc ban đầu"
                });
            }
        }

        db.Tenants.Add(new Tenant
        {
            PropertyId = _propertyId,
            RoomId = dlg.SelectedRoomId,
            FullName = dlg.FullName,
            DateOfBirth = dlg.DateOfBirth,
            Gender = dlg.Gender,
            IdCardNumber = dlg.IdCardNumber,
            OldIdCardNumber = dlg.OldIdCardNumber,
            IdCardIssueDate = dlg.IdCardIssueDate,
            PermanentAddress = dlg.PermanentAddress,
            LicensePlates = dlg.LicensePlates,
            EmergencyContact = dlg.EmergencyContact,
            Phone = dlg.Phone,
            MoveInDate = dlg.MoveInDate,
            OccupantsCount = dlg.OccupantsCount,
            VehiclesCount = dlg.VehiclesCount,
            TemporaryResidenceRegistered = dlg.TemporaryResidenceRegistered,
            TempResidenceExpiry = dlg.TempResidenceExpiry,
            HasActiveContract = false,
            Status = "Đang ở"
        });
        db.SaveChanges();
        LoadTenants();
    }

    private async void EditTenant_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageTenants, _propertyId)) return;
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var tenant = db.Tenants.Find(id);
        if (tenant == null) return;
        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();

        var dlg = new AddTenantDialog(rooms, tenant.RoomId, tenant);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        tenant.FullName = dlg.FullName;
        tenant.DateOfBirth = dlg.DateOfBirth;
        tenant.Gender = dlg.Gender;
        tenant.IdCardNumber = dlg.IdCardNumber;
        tenant.OldIdCardNumber = dlg.OldIdCardNumber;
        tenant.IdCardIssueDate = dlg.IdCardIssueDate;
        tenant.PermanentAddress = dlg.PermanentAddress;
        tenant.LicensePlates = dlg.LicensePlates;
        tenant.EmergencyContact = dlg.EmergencyContact;
        tenant.Phone = dlg.Phone;
        tenant.MoveInDate = dlg.MoveInDate;
        tenant.OccupantsCount = dlg.OccupantsCount;
        tenant.VehiclesCount = dlg.VehiclesCount;
        tenant.TemporaryResidenceRegistered = dlg.TemporaryResidenceRegistered;
        tenant.TempResidenceExpiry = dlg.TempResidenceExpiry;
        tenant.RoomId = dlg.SelectedRoomId;

        if (dlg.SelectedRoomId.HasValue)
        {
            var r = db.Rooms.Find(dlg.SelectedRoomId.Value);
            if (r != null) r.Status = RoomStatus.Occupied;
        }

        db.SaveChanges();
        LoadTenants();
    }

    private void ToggleTempRes_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var t = db.Tenants.Find(id);
        if (t == null) return;

        t.TemporaryResidenceRegistered = !t.TemporaryResidenceRegistered;
        t.TempResidenceExpiry = t.TemporaryResidenceRegistered ? DateTime.Today.AddYears(2) : null;
        db.SaveChanges();
        LoadTenants();
    }

    private async void PaymentHistory_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int tenantId) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        using var db = new AppDbContext();
        var tenant = db.Tenants.Include(t => t.Room).FirstOrDefault(t => t.Id == tenantId);
        if (tenant == null) return;

        var dlg = new TenantPaymentHistoryDialog(_propertyId, tenant);
        await dlg.ShowDialog(owner);
    }

    private async void TransferRoom_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int tenantId) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        using var db = new AppDbContext();
        var tenant = db.Tenants.Include(t => t.Room).FirstOrDefault(t => t.Id == tenantId);
        var prop = db.Properties.Find(_propertyId);
        if (tenant == null || prop == null || tenant.Room == null)
        {
            return;
        }

        var vacantRooms = db.Rooms
            .Where(r => r.PropertyId == _propertyId && r.Status == RoomStatus.Vacant && r.Id != tenant.RoomId)
            .OrderBy(r => r.Floor).ThenBy(r => r.Name)
            .ToList();

        if (!vacantRooms.Any()) return;

        var dlg = new TransferRoomDialog(tenant, tenant.Room, prop, vacantRooms);
        if (await dlg.ShowDialog<bool>(owner))
        {
            LoadTenants();
        }
    }

    private async void ManageRoommates_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int tenantId && TopLevel.GetTopLevel(this) is Window owner)
        {
            var dlg = new RoommatesDialog(tenantId);
            await dlg.ShowDialog(owner);
            LoadTenants();
        }
    }

    private void DeleteTenant_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageTenants, _propertyId)) return;
        if (sender is Button btn && btn.Tag is int id)
        {
            using var db = new AppDbContext();
            using var tx = db.Database.BeginTransaction();
            var t = db.Tenants.Find(id);
            if (t != null)
            {
                t.IsDeleted = !t.IsDeleted;
                if (t.IsDeleted && t.RoomId.HasValue)
                {
                    int oldRoomId = t.RoomId.Value;
                    t.RoomId = null;
                    t.HasActiveContract = false;
                    t.Status = "Đã chuyển đi";
                    bool stillOccupied = db.Tenants.Any(x => x.Id != t.Id && !x.IsDeleted && x.RoomId == oldRoomId);
                    if (!stillOccupied)
                    {
                        var room = db.Rooms.Find(oldRoomId);
                        if (room != null && room.Status == RoomStatus.Occupied)
                            room.Status = RoomStatus.Vacant;
                    }
                }
                db.SaveChanges();
                tx.Commit();
                AuditService.Log(t.IsDeleted ? "Xoá khách thuê" : "Khôi phục khách thuê", t.FullName, $"SĐT: {AuditService.MaskPhone(t.Phone)}", _propertyId);
                LoadTenants();
            }
        }
    }
}

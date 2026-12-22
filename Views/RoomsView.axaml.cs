using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class RoomsView : UserControl
{
    private readonly int _propertyId;
    private string _statusFilter = "All";
    private string _zoneFilter = "Tất cả khu";
    private bool _updatingZones;

    public RoomsView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        LoadRooms();
    }

    private void ZoneFilter_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingZones) return;
        if (ZoneFilterCombo.SelectedItem is string z)
        {
            _zoneFilter = z;
            LoadRooms();
        }
    }

    private void LoadRooms()
    {
        using var db = new AppDbContext();
        var allRooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();

        // Populate Zone filter dropdown
        var zones = allRooms
            .Select(r => string.IsNullOrWhiteSpace(r.Zone) ? "Khu A" : r.Zone.Trim())
            .Distinct()
            .OrderBy(z => z)
            .ToList();
        var zoneOptions = new System.Collections.Generic.List<string> { "Tất cả khu" };
        zoneOptions.AddRange(zones);

        _updatingZones = true;
        ZoneFilterCombo.ItemsSource = zoneOptions;
        if (!zoneOptions.Contains(_zoneFilter)) _zoneFilter = "Tất cả khu";
        ZoneFilterCombo.SelectedItem = _zoneFilter;
        _updatingZones = false;

        var filtered = allRooms.AsEnumerable();
        if (_zoneFilter != "Tất cả khu")
            filtered = filtered.Where(r => (string.IsNullOrWhiteSpace(r.Zone) ? "Khu A" : r.Zone.Trim()) == _zoneFilter);
        if (_statusFilter == "Occupied") filtered = filtered.Where(r => r.Status == RoomStatus.Occupied);
        else if (_statusFilter == "Vacant") filtered = filtered.Where(r => r.Status == RoomStatus.Vacant);
        else if (_statusFilter == "Maintenance") filtered = filtered.Where(r => r.Status == RoomStatus.Maintenance);

        var list = filtered.OrderBy(r => r.Zone).ThenBy(r => r.Floor).ThenBy(r => r.Name).ToList();
        var activeTenants = db.Tenants
            .Where(t => t.PropertyId == _propertyId && !t.IsDeleted && t.RoomId != null)
            .ToList()
            .GroupBy(t => t.RoomId!.Value)
            .ToDictionary(g => g.Key, g => g.First().FullName);

        ZoneGroupsControl.ItemsSource = list
            .GroupBy(r => string.IsNullOrWhiteSpace(r.Zone) ? "Khu A" : r.Zone.Trim())
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                int occ = g.Count(x => x.Status == RoomStatus.Occupied);
                int vac = g.Count(x => x.Status == RoomStatus.Vacant);
                int mnt = g.Count(x => x.Status == RoomStatus.Maintenance);
                return new
                {
                    ZoneName = g.Key,
                    SummaryText = $"{g.Count()} phòng  ({occ} đã thuê · {vac} trống · {mnt} bảo trì)",
                    Rooms = g.OrderBy(r => r.Floor).ThenBy(r => r.Name).Select(r => new
                    {
                        r.Id,
                        Title = $"Phòng {r.Name}",
                        r.StatusLabel,
                        PriceText = $"{r.MonthlyRent:N0}đ / tháng",
                        MetaText = $"Tầng {r.Floor} · {r.AreaSqm} m² · Tối đa {r.MaxOccupants} người",
                        TenantText = activeTenants.TryGetValue(r.Id, out var name) ? $"Khách: {name}" : "Chưa có khách thuê",
                        CardBg = r.Status switch
                        {
                            RoomStatus.Occupied => MakeGradient("#E8F8F0", "#C8ECD9"),
                            RoomStatus.Maintenance => MakeGradient("#FFF2E8", "#FFD8BC"),
                            RoomStatus.Cleaning => MakeGradient("#FEFCE8", "#FDE68A"),
                            _ => MakeGradient("#FFFFFF", "#F1F5F3")
                        },
                        BadgeBg = r.Status switch
                        {
                            RoomStatus.Occupied => new SolidColorBrush(Color.Parse("#FFFFFF")),
                            RoomStatus.Maintenance => new SolidColorBrush(Color.Parse("#FFFFFF")),
                            RoomStatus.Cleaning => new SolidColorBrush(Color.Parse("#FFFFFF")),
                            _ => new SolidColorBrush(Color.Parse("#E9F0EC"))
                        },
                        BadgeFg = r.Status switch
                        {
                            RoomStatus.Occupied => new SolidColorBrush(Color.Parse("#145338")),
                            RoomStatus.Maintenance => new SolidColorBrush(Color.Parse("#C2410C")),
                            RoomStatus.Cleaning => new SolidColorBrush(Color.Parse("#A16207")),
                            _ => new SolidColorBrush(Color.Parse("#5F7368"))
                        }
                    }).ToList()
                };
            }).ToList();
    }

    private static IBrush MakeGradient(string fromHex, string toHex) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new GradientStop(Color.Parse(fromHex), 0),
            new GradientStop(Color.Parse(toHex), 1)
        }
    };

    private void Filter_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            _statusFilter = tag;
            foreach (var b in new[] { FilterAllBtn, FilterOccupiedBtn, FilterVacantBtn, FilterMaintBtn })
            {
                bool active = b == btn;
                b.Classes.Set("dark-pill", active);
                b.Classes.Set("ghost", !active);
            }
            LoadRooms();
        }
    }

    private async void AddRoom_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageRooms, _propertyId)) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        string defaultZone = _zoneFilter == "Tất cả khu" ? "Khu A" : _zoneFilter;
        var dlg = new AddRoomDialog(null, defaultZone);
        var result = await dlg.ShowDialog<bool>(owner);
        if (!result) return;

        using var db = new AppDbContext();
        if (db.Rooms.Any(r => r.PropertyId == _propertyId && r.Name.ToLower() == dlg.RoomName.ToLower()))
        {
            var errDlg = new ConfirmDialog("Trùng tên phòng", $"Phòng '{dlg.RoomName}' đã tồn tại trong cơ sở này. Vui lòng chọn tên khác.", "Đóng");
            await errDlg.ShowDialog<bool>(owner);
            return;
        }
        db.Rooms.Add(new Room
        {
            PropertyId = _propertyId,
            Name = dlg.RoomName,
            Zone = dlg.Zone,
            Floor = dlg.Floor,
            MonthlyRent = dlg.MonthlyRent,
            Deposit = dlg.Deposit,
            AreaSqm = dlg.AreaSqm,
            MaxOccupants = dlg.MaxOccupants,
            Amenities = dlg.Amenities,
            Notes = dlg.Notes,
            Status = RoomStatus.Vacant
        });
        db.SaveChanges();
        AuditService.Log("Thêm phòng mới", $"P.{dlg.RoomName}", $"{dlg.Zone} · Giá {dlg.MonthlyRent:N0}đ/th", _propertyId);
        LoadRooms();
    }

    private async void RoomAssets_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var room = db.Rooms.Find(id);
        var prop = db.Properties.Find(_propertyId);
        if (room == null || prop == null) return;
        string tenantName = db.Tenants.FirstOrDefault(t => t.RoomId == id && !t.IsDeleted)?.FullName ?? "";

        var dlg = new RoomAssetsDialog(room, prop, tenantName);
        await dlg.ShowDialog(owner);
    }

    private void BulkAdd_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageRooms, _propertyId)) return;
        using var db = new AppDbContext();
        string targetZone = _zoneFilter == "Tất cả khu" ? "Khu A" : _zoneFilter;
        var existingRooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();
        var existingNames = existingRooms.Select(r => r.Name).ToHashSet(System.StringComparer.OrdinalIgnoreCase);
        int nextFloor = (existingRooms.Where(r => r.Zone == targetZone).Select(r => (int?)r.Floor).Max() ?? 0) + 1;
        decimal baseRent = existingRooms.Any() ? existingRooms.OrderByDescending(r => r.Id).First().MonthlyRent : 3200000m;

        int added = 0;
        for (int i = 1; i <= 4; i++)
        {
            string roomName = $"{nextFloor}0{i}";
            if (existingNames.Contains(roomName)) continue;
            db.Rooms.Add(new Room
            {
                PropertyId = _propertyId,
                Name = roomName,
                Zone = targetZone,
                Floor = nextFloor,
                MonthlyRent = baseRent,
                Deposit = baseRent,
                AreaSqm = 20,
                MaxOccupants = 2,
                Status = RoomStatus.Vacant
            });
            added++;
        }
        if (added == 0) return;
        db.SaveChanges();
        AuditService.Log("Thêm tầng nhanh", $"{targetZone} · Tầng {nextFloor}", $"Tạo {added} phòng mới", _propertyId);
        LoadRooms();
    }

    private async void SetOccupied_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.Tag is not int id) return;
        using var db = new AppDbContext();
        var room = db.Rooms.Find(id);
        if (room == null) return;

        bool hasTenant = db.Tenants.Any(t => t.RoomId == id && !t.IsDeleted);
        if (!hasTenant && TopLevel.GetTopLevel(this) is Window owner)
        {
            var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();
            var dlg = new AddTenantDialog(rooms, id);
            var ok = await dlg.ShowDialog<bool>(owner);
            if (!ok) return;

            db.Tenants.Add(new Tenant
            {
                PropertyId = _propertyId,
                RoomId = id,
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
                Status = "Đang ở"
            });
            if (dlg.InitialElectricReading.HasValue)
            {
                db.MeterReadings.Add(new MeterReading
                {
                    PropertyId = _propertyId,
                    RoomId = id,
                    Period = dlg.MoveInDate.ToString("MM/yyyy"),
                    PreviousReading = dlg.InitialElectricReading.Value,
                    CurrentReading = dlg.InitialElectricReading.Value,
                    Status = "Đã lưu",
                    WarningNote = "Chỉ số mốc ban đầu"
                });
            }
        }

        room.Status = RoomStatus.Occupied;
        db.SaveChanges();
        AuditService.Log("Nhận phòng thuê tháng", $"P.{room.Name}", "Chuyển trạng thái sang Đã thuê", _propertyId);
        LoadRooms();
    }

    private async void SetVacant_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageRooms, _propertyId)) return;
        if (sender is not MenuItem item || item.Tag is not int id) return;
        using var db = new AppDbContext();
        var room = db.Rooms.Find(id);
        var prop = db.Properties.Find(_propertyId);
        if (room == null || prop == null) return;

        var tenants = db.Tenants.Where(t => t.RoomId == id && !t.IsDeleted).ToList();

        // If room is currently occupied, open Deposit & Checkout Settlement dialog first!
        decimal availableForDebt = 0m;
        bool closeContracts = false;
        if (room.Status == RoomStatus.Occupied && TopLevel.GetTopLevel(this) is Window owner)
        {
            decimal unpaidDebt = db.Invoices
                .Where(i => i.RoomId == id && i.Status != InvoiceStatus.Paid && i.Status != InvoiceStatus.Cancelled)
                .ToList()
                .Sum(i => i.RemainingAmount);
            int lastMeter = db.MeterReadings
                .Where(m => m.RoomId == id)
                .OrderByDescending(m => m.RecordedAt)
                .ThenByDescending(m => m.Id)
                .Select(m => m.CurrentReading)
                .FirstOrDefault();

            string tenantName = tenants.FirstOrDefault()?.FullName ?? "Khách thuê";
            var dlg = new CheckoutSettlementDialog(room, prop, tenantName, unpaidDebt, lastMeter);
            if (!await dlg.ShowDialog<bool>(owner)) return;

            closeContracts = dlg.ShouldCloseContracts;
            availableForDebt = dlg.AvailableDepositForDebt;
        }

        using var tx = db.Database.BeginTransaction();
        if (closeContracts)
        {
            var roomContracts = db.Contracts.Where(c => c.PropertyId == _propertyId && c.RoomName == room.Name && c.Status != "Đã kết thúc").ToList();
            foreach (var c in roomContracts) c.Status = "Đã kết thúc";

            // Chỉ gạch nợ theo đúng số tiền cọc khả dụng (FIFO), không xóa trắng phần nợ vượt quá tiền cọc
            var unpaidInvs = db.Invoices
                .Where(i => i.RoomId == id && i.Status != InvoiceStatus.Paid && i.Status != InvoiceStatus.Cancelled)
                .OrderBy(i => i.DueDate)
                .ThenBy(i => i.Id)
                .ToList();

            decimal remainingDeposit = availableForDebt;
            foreach (var inv in unpaidInvs)
            {
                if (remainingDeposit <= 0) break;
                decimal owed = inv.RemainingAmount;
                if (owed <= 0) continue;

                decimal apply = System.Math.Min(owed, remainingDeposit);
                inv.PaidAmount += apply;
                remainingDeposit -= apply;
                inv.Status = inv.PaidAmount >= inv.TotalAmount ? InvoiceStatus.Paid : InvoiceStatus.Partial;
                inv.Note = inv.Status == InvoiceStatus.Paid
                    ? "Đã khấu trừ cọc khi trả phòng"
                    : $"Đã cấn trừ {apply:N0}đ từ cọc khi trả phòng (còn nợ)";

                db.Payments.Add(new Payment
                {
                    PropertyId = _propertyId,
                    InvoiceId = inv.Id,
                    Amount = apply,
                    PaidAt = System.DateTime.Now,
                    Method = "Khấu trừ cọc",
                    Note = $"Quyết toán trả P.{room.Name}",
                    RecordedBy = AuditService.CurrentUser
                });
            }
        }

        // Check-out active tenants from this room
        foreach (var t in tenants)
        {
            t.RoomId = null;
            t.HasActiveContract = false;
            t.Status = "Đã chuyển đi";
        }

        room.Status = RoomStatus.Vacant;
        db.SaveChanges();
        tx.Commit();
        AuditService.Log("Quyết toán trả phòng", $"P.{room.Name}", "Hoàn tất thanh lý & trả phòng về Trống", _propertyId);
        LoadRooms();
    }

    private void SetMaintenance_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item || item.Tag is not int id) return;
        using var db = new AppDbContext();
        var room = db.Rooms.Find(id);
        if (room != null)
        {
            room.Status = RoomStatus.Maintenance;
            db.SaveChanges();
            LoadRooms();
        }
    }

    private async void EditRoom_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var room = db.Rooms.Find(id);
        if (room == null) return;

        var dlg = new AddRoomDialog(room);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        room.Name = dlg.RoomName;
        room.Zone = dlg.Zone;
        room.Floor = dlg.Floor;
        room.MonthlyRent = dlg.MonthlyRent;
        room.Deposit = dlg.Deposit;
        room.AreaSqm = dlg.AreaSqm;
        room.MaxOccupants = dlg.MaxOccupants;
        room.Amenities = dlg.Amenities;
        room.Notes = dlg.Notes;
        db.SaveChanges();
        AuditService.Log("Cập nhật phòng", $"P.{room.Name}", $"{room.Zone} · Giá {room.MonthlyRent:N0}đ/th", _propertyId);
        LoadRooms();
    }

    private async void DeleteRoom_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageRooms, _propertyId)) return;
        if (sender is not Button btn || btn.Tag is not int id || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var room = db.Rooms.Find(id);
        if (room == null) return;

        if (room.Status == RoomStatus.Occupied || db.Tenants.Any(t => t.RoomId == id && !t.IsDeleted))
        {
            var blk = new ConfirmDialog("Không thể xoá phòng", $"Phòng {room.Name} đang có khách thuê. Vui lòng quyết toán trả phòng hoặc chuyển phòng trước khi xoá.", "Đã hiểu");
            await blk.ShowDialog<bool>(owner);
            return;
        }

        bool hasHistory = db.Invoices.Any(i => i.RoomId == id)
                          || db.MeterReadings.Any(m => m.RoomId == id)
                          || db.HourlyStays.Any(h => h.RoomId == id)
                          || db.Contracts.Any(c => c.PropertyId == _propertyId && c.RoomName == room.Name);
        if (hasHistory)
        {
            var blk = new ConfirmDialog("Không thể xoá phòng", $"Phòng {room.Name} đã phát sinh hoá đơn, công-tơ hoặc hợp đồng lịch sử. Để bảo toàn sổ sách, vui lòng chuyển sang trạng thái Bảo trì thay vì xoá vĩnh viễn.", "Đã hiểu");
            await blk.ShowDialog<bool>(owner);
            return;
        }

        var confirm = new ConfirmDialog("Xoá phòng", $"Bạn có chắc chắn muốn xoá Phòng {room.Name}? Dữ liệu phòng này sẽ bị xoá vĩnh viễn.");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        string deletedName = room.Name;
        db.Rooms.Remove(room);
        db.SaveChanges();
        AuditService.Log("Xoá phòng", $"P.{deletedName}", "Xoá phòng khỏi cơ sở", _propertyId);
        LoadRooms();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class TransferRoomDialog : Window
{
    private readonly Tenant _tenant;
    private readonly Room _oldRoom;
    private readonly Property _prop;
    private readonly List<Room> _vacantRooms;
    private bool _ready;

    public TransferRoomDialog(Tenant tenant, Room oldRoom, Property prop, List<Room> vacantRooms)
    {
        _tenant = tenant;
        _oldRoom = oldRoom;
        _prop = prop;
        _vacantRooms = vacantRooms;
        InitializeComponent();

        TitleText.Text = $"Chuyển phòng · {tenant.FullName}";
        CurrentRoomBox.Text = $"P.{oldRoom.Name} ({oldRoom.MonthlyRent:N0}đ/th · Cọc {oldRoom.Deposit:N0}đ)";

        TargetRoomCombo.ItemsSource = vacantRooms
            .Select(r => $"P.{r.Name} ({r.Zone} · {r.MonthlyRent:N0}đ/th · Cọc {r.Deposit:N0}đ)")
            .ToList();
        if (vacantRooms.Any())
            TargetRoomCombo.SelectedIndex = 0;

        using (var db = new AppDbContext())
        {
            var lastOld = db.MeterReadings
                .Where(m => m.RoomId == oldRoom.Id && m.MeterType == "Electric")
                .OrderByDescending(m => m.RecordedAt).ThenByDescending(m => m.Id)
                .FirstOrDefault();
            int oldVal = lastOld?.CurrentReading ?? 0;
            OldPrevMeterBox.Text = oldVal.ToString();
            OldFinalMeterBox.Text = oldVal.ToString();
        }

        _ready = true;
        SyncNewRoomMeter();
        Recalc();
    }

    private void TargetRoom_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        SyncNewRoomMeter();
        Recalc();
    }

    private void SyncNewRoomMeter()
    {
        if (TargetRoomCombo.SelectedIndex < 0 || TargetRoomCombo.SelectedIndex >= _vacantRooms.Count) return;
        var target = _vacantRooms[TargetRoomCombo.SelectedIndex];
        using var db = new AppDbContext();
        var lastNew = db.MeterReadings
            .Where(m => m.RoomId == target.Id && m.MeterType == "Electric")
            .OrderByDescending(m => m.RecordedAt).ThenByDescending(m => m.Id)
            .FirstOrDefault();
        NewInitMeterBox.Text = (lastNew?.CurrentReading ?? 0).ToString();
    }

    private void Recalc_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_ready) Recalc();
    }

    private void Recalc()
    {
        if (TargetRoomCombo.SelectedIndex < 0 || TargetRoomCombo.SelectedIndex >= _vacantRooms.Count) return;
        var target = _vacantRooms[TargetRoomCombo.SelectedIndex];

        decimal depDiff = target.Deposit - _oldRoom.Deposit;
        int oldPrev = int.TryParse(OldPrevMeterBox.Text, out var op) ? op : 0;
        int oldFin = int.TryParse(OldFinalMeterBox.Text, out var of) ? of : oldPrev;
        int kwh = Math.Max(0, oldFin - oldPrev);
        decimal elecCost = kwh * _prop.ElectricUnitPrice;

        DepositDiffText.Text = depDiff >= 0 ? $"+{depDiff:N0}đ (bù thêm cọc)" : $"{depDiff:N0}đ (hoàn bớt cọc)";
        OldElecCostText.Text = $"{elecCost:N0}đ ({kwh} kWh)";

        decimal net = depDiff + elecCost;
        if (net >= 0)
        {
            NetActionLabel.Text = "Khách cần thanh toán thêm khi chuyển:";
            NetActionAmount.Text = $"{net:N0}đ";
        }
        else
        {
            NetActionLabel.Text = "Chủ nhà hoàn lại chênh lệch cọc cho khách:";
            NetActionAmount.Text = $"{Math.Abs(net):N0}đ";
        }
    }

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        if (TargetRoomCombo.SelectedIndex < 0 || TargetRoomCombo.SelectedIndex >= _vacantRooms.Count) return;
        var target = _vacantRooms[TargetRoomCombo.SelectedIndex];

        int oldPrev = int.TryParse(OldPrevMeterBox.Text, out var op) ? op : 0;
        int oldFin = int.TryParse(OldFinalMeterBox.Text, out var of) ? of : oldPrev;
        int newInit = int.TryParse(NewInitMeterBox.Text, out var ni) ? ni : 0;
        int kwh = Math.Max(0, oldFin - oldPrev);
        decimal elecCost = kwh * _prop.ElectricUnitPrice;

        using var db = new AppDbContext();
        var tEntity = db.Tenants.Find(_tenant.Id);
        var oldREntity = db.Rooms.Find(_oldRoom.Id);
        var newREntity = db.Rooms.Find(target.Id);
        if (tEntity == null || oldREntity == null || newREntity == null) return;

        using var tx = db.Database.BeginTransaction();
        // 1. Move tenant & update room statuses
        tEntity.RoomId = newREntity.Id;
        oldREntity.Status = OldRoomCleaningCheck.IsChecked == true ? RoomStatus.Vacant : RoomStatus.Cleaning;
        newREntity.Status = RoomStatus.Occupied;

        // 2. Update active contract room name & rent
        var activeContracts = db.Contracts
            .Where(c => c.PropertyId == _prop.Id && c.RoomName == oldREntity.Name && c.Status != "Đã kết thúc")
            .ToList();
        foreach (var c in activeContracts)
        {
            c.RoomName = newREntity.Name;
            c.MonthlyRent = newREntity.MonthlyRent;
        }

        // 3. Record meter readings
        string curPeriod = DateTime.Today.ToString("MM/yyyy");
        if (kwh > 0)
        {
            db.MeterReadings.Add(new MeterReading
            {
                PropertyId = _prop.Id,
                RoomId = oldREntity.Id,
                Period = curPeriod,
                MeterType = "Electric",
                PreviousReading = oldPrev,
                CurrentReading = oldFin,
                Status = "Chốt chuyển phòng",
                WarningNote = $"Chốt chuyển sang P.{newREntity.Name}"
            });

            if (CreateElecInvoiceCheck.IsChecked == true && elecCost > 0)
            {
                db.Invoices.Add(new Invoice
                {
                    PropertyId = _prop.Id,
                    RoomId = oldREntity.Id,
                    TenantName = tEntity.FullName,
                    Period = curPeriod,
                    RoomRent = 0,
                    ElectricKwh = kwh,
                    ElectricAmount = elecCost,
                    OtherFees = 0,
                    PaidAmount = 0,
                    DueDate = DateTime.Today.AddDays(3),
                    Status = InvoiceStatus.Unpaid,
                    Note = $"Chốt điện lẻ P.{oldREntity.Name} khi chuyển sang P.{newREntity.Name}"
                });
            }
        }

        if (newInit > 0)
        {
            db.MeterReadings.Add(new MeterReading
            {
                PropertyId = _prop.Id,
                RoomId = newREntity.Id,
                Period = curPeriod,
                MeterType = "Electric",
                PreviousReading = newInit,
                CurrentReading = newInit,
                Status = "Chỉ số đầu",
                WarningNote = $"Khách {tEntity.FullName} chuyển từ P.{oldREntity.Name} sang"
            });
        }

        db.SaveChanges();
        tx.Commit();
        AuditService.Log(
            "Chuyển phòng thuê tháng",
            $"{tEntity.FullName}: P.{oldREntity.Name} → P.{newREntity.Name}",
            $"Điện chốt {kwh} kWh ({elecCost:N0}đ) · Cọc mới {newREntity.Deposit:N0}đ",
            _prop.Id);

        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}


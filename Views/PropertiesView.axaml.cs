using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class PropertiesView : UserControl
{
    private int _currentPropertyId;
    private readonly Action<int> _onPropertiesChanged;

    public PropertiesView(int currentPropertyId, Action<int> onPropertiesChanged)
    {
        _currentPropertyId = currentPropertyId;
        _onPropertiesChanged = onPropertiesChanged;
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        using var db = new AppDbContext();
        var props = db.Properties.OrderBy(p => p.Id).ToList();
        var allRooms = db.Rooms.ToList();
        var allTenants = db.Tenants.Where(t => !t.IsDeleted).ToList();
        var allInvoices = db.Invoices.ToList();

        var activeProp = props.FirstOrDefault(p => p.Id == _currentPropertyId) ?? props.FirstOrDefault();
        if (activeProp != null) _currentPropertyId = activeProp.Id;

        int totalRooms = allRooms.Count;
        int occRooms = allRooms.Count(r => r.Status == RoomStatus.Occupied);
        int vacRooms = allRooms.Count(r => r.Status == RoomStatus.Vacant);
        decimal totalPaid = allInvoices.Sum(i => i.PaidAmount);
        decimal totalDebt = allInvoices.Sum(i => i.RemainingAmount);

        KpiBranches.Text = $"{props.Count} cơ sở";
        KpiActiveBranchSub.Text = activeProp != null ? $"Đang chọn: {activeProp.Name}" : "—";
        KpiTotalRooms.Text = $"{totalRooms} phòng";
        KpiRoomsSub.Text = $"{occRooms} đang thuê · {vacRooms} trống";
        KpiTotalCollected.Text = $"{totalPaid:N0}đ";
        KpiTenantsSub.Text = $"{allTenants.Sum(t => Math.Max(1, t.OccupantsCount))} nhân khẩu đang ở";
        KpiTotalDebt.Text = $"{totalDebt:N0}đ";

        bool canDeleteAny = props.Count > 1;

        PropertiesGrid.ItemsSource = props.Select((p, idx) =>
        {
            var pRooms = allRooms.Where(r => r.PropertyId == p.Id).ToList();
            int pOcc = pRooms.Count(r => r.Status == RoomStatus.Occupied);
            var pInvs = allInvoices.Where(i => i.PropertyId == p.Id).ToList();
            decimal pPaid = pInvs.Sum(i => i.PaidAmount);
            decimal pDebt = pInvs.Sum(i => i.RemainingAmount);
            bool isCurrent = p.Id == _currentPropertyId;

            return new
            {
                Index = idx + 1,
                p.Id,
                Code = string.IsNullOrEmpty(p.Code) ? $"CS{p.Id}" : p.Code,
                NameDisplay = isCurrent ? $"{p.Name}  [Đang chọn]" : p.Name,
                AddressDisplay = string.IsNullOrWhiteSpace(p.Address) ? "—" : p.Address,
                RoomsSummary = $"{pRooms.Count} phòng ({pOcc} thuê)",
                PricingSummary = $"{p.ElectricUnitPrice:N0}đ/kWh · {p.WaterUnitPrice:N0}đ",
                BankSummary = string.IsNullOrWhiteSpace(p.BankAccountNumber) ? "Chưa cấu hình" : $"{p.BankName} · {p.BankAccountNumber}",
                FinanceSummary = $"{pPaid:N0}đ / Nợ {pDebt:N0}đ",
                SelectBtnText = isCurrent ? "Đang mở" : "Chọn mở",
                CanSelect = !isCurrent,
                CanDelete = canDeleteAny
            };
        }).ToList();
    }

    private void SelectBranch_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int pid) return;
        _currentPropertyId = pid;
        _onPropertiesChanged(pid);
        LoadData();
        ShowToast("Đã chuyển sang cơ sở được chọn!");
    }

    private async void AddProperty_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageProperties)) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var currentTemplate = db.Properties.Find(_currentPropertyId) ?? db.Properties.FirstOrDefault();

        var dlg = new PropertyEditDialog(null, currentTemplate);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        var newProp = new Property
        {
            Name = dlg.PropName,
            Code = dlg.PropCode,
            Address = dlg.PropAddress,
            BankName = dlg.BankName,
            BankAccountNumber = dlg.BankAccountNumber,
            BankAccountHolder = dlg.BankAccountHolder,
            ElectricUnitPrice = dlg.ElectricUnitPrice,
            WaterUnitPrice = dlg.WaterUnitPrice,
            WifiFee = dlg.WifiFee,
            TrashFee = dlg.TrashFee
        };
        db.Properties.Add(newProp);
        db.SaveChanges();

        DbSeeder.EnsureSafetyChecklist(db, newProp.Id);
        DbSeeder.EnsureMinibarDefaults(db, newProp.Id);
        AuditService.Log("Thêm cơ sở mới", newProp.Name, newProp.Address, newProp.Id);

        _currentPropertyId = newProp.Id;
        _onPropertiesChanged(newProp.Id);
        LoadData();
        ShowToast($"Đã tạo và chuyển sang cơ sở mới: {newProp.Name}");
    }

    private async void EditProperty_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageProperties)) return;
        if (sender is not Button btn || btn.Tag is not int pid || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var prop = db.Properties.Find(pid);
        if (prop == null) return;

        var dlg = new PropertyEditDialog(prop);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        prop.Name = dlg.PropName;
        prop.Code = dlg.PropCode;
        prop.Address = dlg.PropAddress;
        prop.BankName = dlg.BankName;
        prop.BankAccountNumber = dlg.BankAccountNumber;
        prop.BankAccountHolder = dlg.BankAccountHolder;
        prop.ElectricUnitPrice = dlg.ElectricUnitPrice;
        prop.WaterUnitPrice = dlg.WaterUnitPrice;
        prop.WifiFee = dlg.WifiFee;
        prop.TrashFee = dlg.TrashFee;
        db.SaveChanges();

        AuditService.Log("Cập nhật thông tin cơ sở", prop.Name, prop.Address, prop.Id);
        _onPropertiesChanged(_currentPropertyId);
        LoadData();
        ShowToast($"Đã cập nhật thông tin cơ sở: {prop.Name}");
    }

    private async void DeleteProperty_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageProperties)) return;
        if (sender is not Button btn || btn.Tag is not int pid || TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        if (db.Properties.Count() <= 1)
        {
            ShowToast("Cần giữ lại ít nhất 1 cơ sở hoạt động.");
            return;
        }

        var prop = db.Properties.Find(pid);
        if (prop == null) return;

        var confirm = new ConfirmDialog(
            "Xoá cơ sở",
            $"Bạn có chắc chắn muốn xoá vĩnh viễn cơ sở \"{prop.Name}\" cùng toàn bộ phòng, khách thuê và hoá đơn của cơ sở này?");
        if (!await confirm.ShowDialog<bool>(owner)) return;

        string delName = prop.Name;
        db.Rooms.RemoveRange(db.Rooms.Where(x => x.PropertyId == pid));
        db.Tenants.RemoveRange(db.Tenants.Where(x => x.PropertyId == pid));
        db.SafetyChecks.RemoveRange(db.SafetyChecks.Where(x => x.PropertyId == pid));
        db.MeterReadings.RemoveRange(db.MeterReadings.Where(x => x.PropertyId == pid));
        db.Invoices.RemoveRange(db.Invoices.Where(x => x.PropertyId == pid));
        db.Contracts.RemoveRange(db.Contracts.Where(x => x.PropertyId == pid));
        db.Expenses.RemoveRange(db.Expenses.Where(x => x.PropertyId == pid));
        db.MaintenanceTickets.RemoveRange(db.MaintenanceTickets.Where(x => x.PropertyId == pid));
        db.RoomBookings.RemoveRange(db.RoomBookings.Where(x => x.PropertyId == pid));
        db.PriceHistories.RemoveRange(db.PriceHistories.Where(x => x.PropertyId == pid));
        db.HourlyStays.RemoveRange(db.HourlyStays.Where(x => x.PropertyId == pid));
        db.MinibarItems.RemoveRange(db.MinibarItems.Where(x => x.PropertyId == pid));
        db.ShiftHandovers.RemoveRange(db.ShiftHandovers.Where(x => x.PropertyId == pid));
        db.RoomAssets.RemoveRange(db.RoomAssets.Where(x => x.PropertyId == pid));
        db.Properties.Remove(prop);
        db.SaveChanges();

        AuditService.Log("Xoá cơ sở", delName, $"Đã xoá cơ sở ID={pid}");
        var fallback = db.Properties.OrderBy(p => p.Id).First();
        _currentPropertyId = fallback.Id;
        _onPropertiesChanged(_currentPropertyId);
        LoadData();
        ShowToast($"Đã xoá cơ sở: {delName}");
    }

    private void ShowToast(string msg)
    {
        ToastText.Text = msg;
        ToastText.IsVisible = true;
    }
}


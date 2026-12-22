using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Dialogs;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Views;

public partial class ContractsView : UserControl
{
    private readonly int _propertyId;

    public ContractsView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        LoadContracts();
    }

    private void LoadContracts()
    {
        using var db = new AppDbContext();
        ContractsGrid.ItemsSource = db.Contracts
            .Where(c => c.PropertyId == _propertyId)
            .OrderByDescending(c => c.Id)
            .ToList()
            .Select((c, idx) => new
            {
                Index = idx + 1,
                c.Id,
                c.Code,
                RoomName = $"P.{c.RoomName}",
                c.TenantName,
                TermLabel = $"{c.StartDate:dd/MM/yyyy} → {c.EndDate:dd/MM/yyyy}",
                RentStr = $"{c.MonthlyRent:N0}đ",
                LandlordLabel = c.LandlordSigned ? "✓ Đã ký" : "Chờ ký",
                TenantOtpLabel = c.TenantOtpSigned ? "✓ Đã ký" : "Chờ ký",
                c.Status
            }).ToList();
    }

    private async void CreateContract_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageContracts, _propertyId)) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        using var db = new AppDbContext();
        var rooms = db.Rooms.Where(r => r.PropertyId == _propertyId).ToList();
        var tenants = db.Tenants.Where(t => t.PropertyId == _propertyId && !t.IsDeleted).ToList();

        var dlg = new CreateContractDialog(rooms, tenants);
        if (!await dlg.ShowDialog<bool>(owner)) return;

        bool hasExistingActive = db.Contracts.Any(c =>
            c.PropertyId == _propertyId &&
            c.RoomName == dlg.SelectedRoomName &&
            c.Status != "Đã kết thúc");
        if (hasExistingActive)
        {
            var warn = new ConfirmDialog("Trùng hợp đồng", $"Phòng {dlg.SelectedRoomName} hiện đang có hợp đồng chưa kết thúc. Vui lòng kết thúc hợp đồng cũ trước khi lập hợp đồng mới.", "Đã hiểu");
            await warn.ShowDialog<bool>(owner);
            return;
        }

        using var tx = db.Database.BeginTransaction();
        int seq = db.Contracts.Count(c => c.PropertyId == _propertyId) + 1;
        var contract = new Contract
        {
            PropertyId = _propertyId,
            Code = $"HD-{DateTime.Now:yyyy}-{dlg.SelectedRoomName}-{seq:D2}",
            RoomName = dlg.SelectedRoomName,
            TenantName = dlg.SelectedTenantName,
            StartDate = dlg.StartDate,
            EndDate = dlg.StartDate.AddMonths(dlg.DurationMonths),
            MonthlyRent = dlg.MonthlyRent,
            LandlordSigned = true,
            TenantOtpSigned = false,
            Status = "Chờ ký"
        };
        db.Contracts.Add(contract);

        var matchedTenant = db.Tenants.FirstOrDefault(t => t.PropertyId == _propertyId && !t.IsDeleted && t.FullName == dlg.SelectedTenantName);
        if (matchedTenant != null) matchedTenant.HasActiveContract = true;

        db.SaveChanges();
        tx.Commit();
        AuditService.Log("Lập hợp đồng thuê", contract.Code, $"P.{contract.RoomName} · Khách: {contract.TenantName}", _propertyId);
        LoadContracts();
    }

    private void SignContract_Click(object? sender, RoutedEventArgs e)
    {
        if (!SessionService.EnsureActionAllowed(AppPermission.ManageContracts, _propertyId)) return;
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var c = db.Contracts.Find(id);
        if (c == null) return;
        c.LandlordSigned = true;
        c.TenantOtpSigned = true;
        c.Status = "Hiệu lực";
        var matchedTenant = db.Tenants.FirstOrDefault(t => t.PropertyId == _propertyId && !t.IsDeleted && t.FullName == c.TenantName);
        if (matchedTenant != null) matchedTenant.HasActiveContract = true;
        db.SaveChanges();
        AuditService.Log("Ký xác nhận hợp đồng", c.Code, $"P.{c.RoomName} · Hiệu lực", _propertyId);
        LoadContracts();
    }

    private void PrintContract_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var c = db.Contracts.Find(id);
        var prop = db.Properties.Find(_propertyId);
        if (c == null || prop == null) return;

        var room = db.Rooms.FirstOrDefault(r => r.PropertyId == _propertyId && r.Name == c.RoomName);
        var tenant = db.Tenants.FirstOrDefault(t => t.PropertyId == _propertyId && t.FullName == c.TenantName && !t.IsDeleted);
        var ownerStaff = db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault(s => s.Role == "Chủ nhà" || s.Role == "Quản lý")
                         ?? db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
        string ownerPhone = ownerStaff?.Phone ?? string.Empty;
        decimal deposit = room?.Deposit ?? c.MonthlyRent;
        string assets = string.IsNullOrWhiteSpace(room?.Amenities)
            ? "Máy lạnh, Giường nệm, Tủ quần áo, 02 bộ chìa khoá phòng & cổng"
            : room.Amenities;

        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? string.Empty);

        var html = $@"<!DOCTYPE html>
<html lang=""vi"">
<head>
<meta charset=""utf-8""/>
<title>Hợp đồng thuê phòng {E(c.Code)}</title>
<style>
  @page {{ size: A4; margin: 16mm 18mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 13.5px; line-height: 1.55; color: #111; }}
  .center {{ text-align: center; }}
  .bold {{ font-weight: bold; }}
  .h1 {{ font-size: 17px; font-weight: bold; margin: 12px 0 4px; text-transform: uppercase; }}
  .sec {{ font-weight: bold; margin-top: 12px; text-transform: uppercase; }}
  table {{ width: 100%; border-collapse: collapse; margin-top: 8px; }}
  th, td {{ border: 1px solid #444; padding: 6px 8px; text-align: left; font-size: 12.5px; }}
  .sign-grid {{ display: flex; justify-content: space-between; margin-top: 28px; text-align: center; }}
  .sign-box {{ width: 45%; }}
</style>
</head>
<body onload=""window.print()"">
  <div class=""center bold"">CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</div>
  <div class=""center bold"" style=""text-decoration: underline;"">Độc lập - Tự do - Hạnh phúc</div>
  <div class=""center h1"">HỢP ĐỒNG THUÊ PHÒNG TRỌ</div>
  <div class=""center"">Số: <b>{E(c.Code)}</b> &nbsp;·&nbsp; Ngày lập: {DateTime.Now:dd/MM/yyyy}</div>

  <div class=""sec"">I. BÊN CHO THUÊ (BÊN A):</div>
  <div>- Đại diện chủ nhà: <b>{E(prop.BankAccountHolder)}</b> &nbsp;·&nbsp; SĐT: <b>{E(string.IsNullOrEmpty(ownerPhone) ? "...................." : ownerPhone)}</b></div>
  <div>- Cơ sở cho thuê: <b>{E(prop.Name)}</b></div>
  <div>- Địa chỉ: {E(prop.Address)}</div>
  <div>- Tài khoản nhận tiền: <b>{E(prop.BankName)} - {E(prop.BankAccountNumber)}</b> ({E(prop.BankAccountHolder)})</div>

  <div class=""sec"">II. BÊN THUÊ PHÒNG (BÊN B):</div>
  <div>- Họ và tên: <b>{E(c.TenantName)}</b> &nbsp;·&nbsp; SĐT: <b>{E(tenant?.Phone ?? "....................")}</b></div>
  <div>- Số CCCD: <b>{E(tenant?.IdCardNumber ?? "....................")}</b> &nbsp;·&nbsp; Ngày cấp: {(tenant?.IdCardIssueDate.HasValue == true ? tenant.IdCardIssueDate.Value.ToString("dd/MM/yyyy") : "..../..../......")}</div>
  <div>- Địa chỉ thường trú: {E(tenant?.PermanentAddress ?? "............................................................")}</div>

  <div class=""sec"">III. NỘI DUNG THOẢ THUẬN:</div>
  <div><b>Điều 1. Đối tượng &amp; Thời hạn thuê:</b> Bên A đồng ý cho Bên B thuê <b>Phòng {E(c.RoomName)}</b> (Diện tích: {room?.AreaSqm ?? 20} m², tối đa {room?.MaxOccupants ?? 2} người) từ ngày <b>{c.StartDate:dd/MM/yyyy}</b> đến ngày <b>{c.EndDate:dd/MM/yyyy}</b>.</div>
  <div><b>Điều 2. Giá thuê, tiền cọc &amp; chi phí dịch vụ:</b></div>
  <div>- Giá thuê phòng: <b>{c.MonthlyRent:N0} VNĐ / tháng</b> (thanh toán từ ngày 01 đến ngày 05 hàng tháng).</div>
  <div>- Tiền đặt cọc: <b>{deposit:N0} VNĐ</b> (hoàn trả 100% khi hết hạn hợp đồng và báo trước 30 ngày, không hư hại tài sản).</div>
  <div>- Đơn giá dịch vụ: Điện <b>{prop.ElectricUnitPrice:N0}đ/kWh</b> · Nước <b>{prop.WaterUnitPrice:N0}đ/tháng</b> · Wifi <b>{prop.WifiFee:N0}đ/tháng</b> · Rác <b>{prop.TrashFee:N0}đ/tháng</b>.</div>
  <div><b>Điều 3. Quyền và nghĩa vụ:</b> Bên B có trách nhiệm giữ gìn tài sản, vệ sinh chung, chấp hành quy định PCCC &amp; đăng ký tạm trú theo pháp luật. Không tự ý chuyển nhượng phòng khi chưa có sự đồng ý của Bên A.</div>

  <div class=""sec"">IV. PHỤ LỤC BÀN GIAO TÀI SẢN KÈM PHÒNG:</div>
  <table>
    <tr><th>STT</th><th>Danh mục tài sản bàn giao</th><th>Tình trạng</th></tr>
    <tr><td>1</td><td>{E(assets)}</td><td>Mới / Hoạt động tốt</td></tr>
  </table>

  <div class=""sign-grid"">
    <div class=""sign-box"">
      <div class=""bold"">ĐẠI DIỆN BÊN A (CHỦ NHÀ)</div>
      <div style=""font-style:italic;font-size:12px;"">(Ký và ghi rõ họ tên)</div>
      <div style=""margin-top:65px;font-weight:bold;"">{E(prop.BankAccountHolder)}</div>
    </div>
    <div class=""sign-box"">
      <div class=""bold"">ĐẠI DIỆN BÊN B (NGƯỜI THUÊ)</div>
      <div style=""font-style:italic;font-size:12px;"">(Ký và ghi rõ họ tên)</div>
      <div style=""margin-top:65px;font-weight:bold;"">{E(c.TenantName)}</div>
    </div>
  </div>
</body>
</html>";

        var safeCode = string.Concat(c.Code.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
        var path = Path.Combine(Path.GetTempPath(), $"HopDong_{safeCode}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}

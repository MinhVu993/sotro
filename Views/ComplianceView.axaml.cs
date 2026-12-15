using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Views;

public partial class ComplianceView : UserControl
{
    private readonly int _propertyId;

    private record ResidentRow(
        int Index,
        string RoomName,
        string FullName,
        string Role,
        string DobStr,
        string Gender,
        string IdCard,
        string Address,
        string Plates,
        string MoveInStr,
        string ExpiryStr,
        string AlertText,
        bool HasIssue,
        bool IsRegistered,
        string ActionKey,
        string ActionBtnText);

    private List<ResidentRow> _residentRows = new();

    public ComplianceView(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        using var db = new AppDbContext();
        DbSeeder.EnsureSafetyChecklist(db, _propertyId);

        var activeTenants = db.Tenants.Include(t => t.Room)
            .Where(t => t.PropertyId == _propertyId && !t.IsDeleted && t.RoomId != null)
            .OrderBy(t => t.Room!.Name)
            .ToList();

        var tenantIds = activeTenants.Select(t => t.Id).ToList();
        var roommates = db.Roommates.Where(r => tenantIds.Contains(r.TenantId)).ToList();

        var rows = new List<ResidentRow>();
        int idx = 1;

        foreach (var t in activeTenants)
        {
            rows.Add(BuildResidentRow(
                idx++,
                $"P.{t.Room?.Name}",
                t.FullName,
                "Đại diện phòng",
                t.DateOfBirth,
                t.Gender,
                t.IdCardNumber,
                t.PermanentAddress,
                t.LicensePlates,
                t.MoveInDate,
                t.TemporaryResidenceRegistered,
                t.TempResidenceExpiry,
                $"T:{t.Id}"));

            foreach (var rm in roommates.Where(r => r.TenantId == t.Id))
            {
                rows.Add(BuildResidentRow(
                    idx++,
                    $"P.{t.Room?.Name}",
                    rm.FullName,
                    rm.Relationship,
                    rm.DateOfBirth,
                    rm.Gender,
                    rm.IdCardNumber,
                    rm.PermanentAddress,
                    "—",
                    t.MoveInDate,
                    rm.TemporaryResidenceRegistered,
                    rm.TempResidenceExpiry,
                    $"R:{rm.Id}"));
            }
        }

        _residentRows = rows;
        ResidentsGrid.ItemsSource = rows;

        int regCount = rows.Count(r => r.IsRegistered);
        int warnCount = rows.Count(r => r.HasIssue);

        KpiTotalResidents.Text = rows.Count.ToString();
        KpiResidentsSub.Text = $"{activeTenants.Count} đại diện · {roommates.Count} ở chung";
        KpiRegistered.Text = $"{regCount}/{rows.Count}";
        KpiWarnings.Text = warnCount.ToString();

        // PCCC & ANTT checklist
        var checks = db.SafetyChecks.Where(s => s.PropertyId == _propertyId).OrderBy(s => s.Id).ToList();
        int passCount = checks.Count(c => c.IsCompliant);
        KpiPcccScore.Text = $"{passCount}/{checks.Count}";

        PcccGrid.ItemsSource = checks.Select(c => new
        {
            c.Id,
            c.Category,
            c.Title,
            c.Requirement,
            c.IsCompliant,
            StatusText = c.IsCompliant ? "✓ Đạt chuẩn" : "⚠️ Chưa đạt"
        }).ToList();
    }

    private static ResidentRow BuildResidentRow(
        int index, string roomName, string fullName, string role,
        DateTime? dob, string gender, string idCard, string address, string plates,
        DateTime moveIn, bool isRegistered, DateTime? expiry, string actionKey)
    {
        var issues = new List<string>();
        if (string.IsNullOrWhiteSpace(idCard)) issues.Add("Thiếu CCCD");
        if (!isRegistered)
        {
            int days = (int)(DateTime.Today - moveIn.Date).TotalDays;
            issues.Add(days >= 30 ? $"QUÁ HẠN ({days} ngày chưa ĐK)" : "Chưa khai báo tạm trú");
        }
        else if (expiry.HasValue && expiry.Value < DateTime.Today)
        {
            issues.Add("HẾT HẠN tạm trú");
        }
        else if (expiry.HasValue && expiry.Value <= DateTime.Today.AddDays(30))
        {
            issues.Add($"Sắp hết hạn ({expiry.Value:dd/MM/yy})");
        }

        string alert = issues.Count > 0 ? string.Join(" · ", issues) : "Hợp lệ";
        return new ResidentRow(
            index,
            roomName,
            fullName,
            role,
            dob.HasValue ? dob.Value.ToString("dd/MM/yyyy") : "—",
            string.IsNullOrEmpty(gender) ? "—" : gender,
            string.IsNullOrEmpty(idCard) ? "THIẾU" : idCard,
            string.IsNullOrEmpty(address) ? "—" : address,
            string.IsNullOrEmpty(plates) ? "—" : plates,
            moveIn.ToString("dd/MM/yyyy"),
            expiry.HasValue ? expiry.Value.ToString("dd/MM/yyyy") : "—",
            alert,
            issues.Count > 0,
            isRegistered,
            actionKey,
            isRegistered ? "Gia hạn +2 năm" : "✓ Đã khai báo");
    }

    private void ShowResidentsTab_Click(object? sender, RoutedEventArgs e)
    {
        ResidentsPanel.IsVisible = true;
        PcccPanel.IsVisible = false;
        TabResidentsBtn.Classes.Set("dark-pill", true);
        TabResidentsBtn.Classes.Set("ghost", false);
        TabPcccBtn.Classes.Set("dark-pill", false);
        TabPcccBtn.Classes.Set("ghost", true);
    }

    private void ShowPcccTab_Click(object? sender, RoutedEventArgs e)
    {
        ResidentsPanel.IsVisible = false;
        PcccPanel.IsVisible = true;
        TabResidentsBtn.Classes.Set("dark-pill", false);
        TabResidentsBtn.Classes.Set("ghost", true);
        TabPcccBtn.Classes.Set("dark-pill", true);
        TabPcccBtn.Classes.Set("ghost", false);
    }

    private void MarkRegistered_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string key) return;
        var parts = key.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out int id)) return;

        using var db = new AppDbContext();
        if (parts[0] == "T")
        {
            var t = db.Tenants.Find(id);
            if (t != null)
            {
                t.TemporaryResidenceRegistered = true;
                t.TempResidenceExpiry = DateTime.Today.AddYears(2);
            }
        }
        else if (parts[0] == "R")
        {
            var r = db.Roommates.Find(id);
            if (r != null)
            {
                r.TemporaryResidenceRegistered = true;
                r.TempResidenceExpiry = DateTime.Today.AddYears(2);
            }
        }
        db.SaveChanges();
        LoadData();
        ShowStatus("✓ Đã cập nhật trạng thái tạm trú (hạn 2 năm).");
    }

    private void ToggleSafety_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.Tag is not int id) return;
        using var db = new AppDbContext();
        var item = db.SafetyChecks.Find(id);
        if (item == null) return;
        item.IsCompliant = cb.IsChecked == true;
        item.UpdatedAt = DateTime.Now;
        db.SaveChanges();
        LoadData();
    }

    private void ExportResidentsCsv_Click(object? sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("STT,PHÒNG,HỌ VÀ TÊN,VAI TRÒ,NGÀY SINH,GIỚI TÍNH,SỐ CCCD,ĐỊA CHỈ THƯỜNG TRÚ,BIỂN SỐ XE,NGÀY VÀO,HẠN TẠM TRÚ,TRẠNG THÁI");
        foreach (var r in _residentRows)
        {
            sb.AppendLine($"{r.Index},\"{r.RoomName}\",\"{r.FullName}\",\"{r.Role}\",\"{r.DobStr}\",\"{r.Gender}\",\"'{r.IdCard}\",\"{r.Address}\",\"{r.Plates}\",\"{r.MoveInStr}\",\"{r.ExpiryStr}\",\"{r.AlertText}\"");
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"SoTamTru_NhanKhau_{DateTime.Now:yyyyMMdd}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        ShowStatus($"Đã xuất: {Path.GetFileName(path)} (Desktop)");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void ExportAsmCsv_Click(object? sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("STT,HoVaTen,NgaySinh,GioiTinh,QuocTich,LoaiGiayTo,SoDinhDanh_CCCD,DiaChiThuongTru,TenPhong,VaiTroCuTru,NgayDen,HanTamTru,BienSoXe,LyDoLuuTru");
        foreach (var r in _residentRows)
        {
            string cccd = r.IdCard == "THIẾU" ? "" : $"'{r.IdCard}";
            string dob = r.DobStr == "—" ? "" : r.DobStr;
            string gender = r.Gender == "—" ? "" : r.Gender;
            string addr = r.Address == "—" ? "" : r.Address;
            string exp = r.ExpiryStr == "—" ? "" : r.ExpiryStr;
            string plates = r.Plates == "—" ? "" : r.Plates;
            sb.AppendLine($"{r.Index},\"{r.FullName}\",\"{dob}\",\"{gender}\",Việt Nam,CCCD,\"{cccd}\",\"{addr}\",\"{r.RoomName}\",\"{r.Role}\",\"{r.MoveInStr}\",\"{exp}\",\"{plates}\",Thuê trọ dài hạn");
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"ASM_BoCongAn_NhanKhau_{DateTime.Now:yyyyMMdd}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        ShowStatus($"Đã xuất chuẩn ASM Bộ Công an: {Path.GetFileName(path)} (Desktop)");
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void PrintResidentsA4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? string.Empty);

        using var db = new AppDbContext();
        var prop = db.Properties.Find(_propertyId);
        if (prop == null) return;

        var trs = new StringBuilder();
        foreach (var r in _residentRows)
        {
            trs.AppendLine($"<tr><td>{r.Index}</td><td>{E(r.RoomName)}</td><td><b>{E(r.FullName)}</b><br/><small>{E(r.Role)}</small></td><td>{E(r.DobStr)}</td><td>{E(r.Gender)}</td><td>{E(r.IdCard)}</td><td>{E(r.Address)}</td><td>{E(r.Plates)}</td><td>{E(r.ExpiryStr)}</td></tr>");
        }

        var html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Sổ Quản Lý Nhân Khẩu</title>
<style>
  @page {{ size: A4 landscape; margin: 12mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 12px; color: #111; }}
  .center {{ text-align: center; }}
  table {{ width: 100%; border-collapse: collapse; margin-top: 10px; }}
  th, td {{ border: 1px solid #333; padding: 5px 6px; text-align: left; }}
  th {{ background: #f3f4f6; }}
</style></head><body onload=""window.print()"">
  <div class=""center""><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/><u>Độc lập - Tự do - Hạnh phúc</u></div>
  <h2 class=""center"" style=""margin:10px 0 4px;"">SỔ QUẢN LÝ NHÂN KHẨU LƯU TRÚ / TẠM TRÚ</h2>
  <div class=""center"">Cơ sở: <b>{E(prop.Name)}</b> · Địa chỉ: {E(prop.Address)} · Ngày lập: {DateTime.Now:dd/MM/yyyy}</div>
  <table>
    <tr><th>STT</th><th>Phòng</th><th>Họ và tên</th><th>Ngày sinh</th><th>Giới</th><th>Số CCCD</th><th>Địa chỉ thường trú</th><th>Biển số xe</th><th>Hạn tạm trú</th></tr>
    {trs}
  </table>
  <div style=""margin-top:20px;text-align:right;padding-right:40px;""><b>CHỦ CƠ SỞ CHO THUÊ</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(prop.BankAccountHolder)}</b></div>
</body></html>";

        var path = Path.Combine(Path.GetTempPath(), $"SoNhanKhau_{DateTime.Now:yyyyMMddHHmm}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void PrintPcccA4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? string.Empty);

        using var db = new AppDbContext();
        var prop = db.Properties.Find(_propertyId);
        var checks = db.SafetyChecks.Where(s => s.PropertyId == _propertyId).OrderBy(s => s.Id).ToList();
        if (prop == null) return;

        var trs = new StringBuilder();
        int i = 1;
        foreach (var c in checks)
        {
            trs.AppendLine($"<tr><td>{i++}</td><td>{E(c.Category)}</td><td><b>{E(c.Title)}</b></td><td>{E(c.Requirement)}</td><td style='text-align:center;font-weight:bold;'>{(c.IsCompliant ? "ĐẠT" : "CHƯA ĐẠT")}</td></tr>");
        }

        var html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Biên bản Tự kiểm tra PCCC</title>
<style>
  @page {{ size: A4; margin: 15mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 13px; color: #111; line-height: 1.5; }}
  .center {{ text-align: center; }}
  table {{ width: 100%; border-collapse: collapse; margin-top: 12px; }}
  th, td {{ border: 1px solid #333; padding: 6px 8px; text-align: left; font-size: 12px; }}
  th {{ background: #f3f4f6; }}
</style></head><body onload=""window.print()"">
  <div class=""center""><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/><u>Độc lập - Tự do - Hạnh phúc</u></div>
  <h2 class=""center"" style=""margin:12px 0 4px;"">BIÊN BẢN TỰ KIỂM TRA AN TOÀN PCCC &amp; ANTT NHÀ TRỌ</h2>
  <div class=""center"">Cơ sở: <b>{E(prop.Name)}</b> · Địa chỉ: {E(prop.Address)}<br/>Thời gian kiểm tra: {DateTime.Now:HH:mm dd/MM/yyyy} · Kết quả: <b>{checks.Count(c => c.IsCompliant)}/{checks.Count} hạng mục đạt</b></div>
  <table>
    <tr><th>STT</th><th>Nhóm</th><th>Hạng mục kiểm tra</th><th>Yêu cầu quy định</th><th>Kết quả</th></tr>
    {trs}
  </table>
  <div style=""margin-top:26px;display:flex;justify-content:space-between;text-align:center;"">
    <div style=""width:45%""><b>XÁC NHẬN CÔNG AN PHƯỜNG/XÃ</b><br/><i>(Nếu kiểm tra định kỳ)</i></div>
    <div style=""width:45%""><b>CHỦ CƠ SỞ TỰ KIỂM TRA</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(prop.BankAccountHolder)}</b></div>
  </div>
</body></html>";

        var path = Path.Combine(Path.GetTempPath(), $"BienBanPCCC_{DateTime.Now:yyyyMMddHHmm}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private async void OpenLegalForms_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var dlg = new UniStayDesktop.Dialogs.LegalFormsDialog(_propertyId);
        await dlg.ShowDialog(owner);
    }

    private void ShowStatus(string msg)
    {
        ActionStatusText.Text = msg;
        ActionStatusText.IsVisible = true;
    }
}

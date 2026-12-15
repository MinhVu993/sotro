using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Dialogs;

public partial class RoomAssetsDialog : Window
{
    private readonly Room _room;
    private readonly Property _property;
    private readonly string _tenantName;

    public decimal DamagedCompensationTotal { get; private set; }
    public string DamagedSummary { get; private set; } = string.Empty;

    public RoomAssetsDialog(Room room, Property property, string tenantName = "")
    {
        _room = room;
        _property = property;
        _tenantName = tenantName;
        InitializeComponent();

        HeaderTitle.Text = $"Danh mục tài sản bàn giao · Phòng {room.Name} ({room.Zone})";
        if (!string.IsNullOrEmpty(tenantName))
            HeaderSub.Text = $"Khách đang thuê: {tenantName} — Bấm 'Đổi TT' sang 'Hư hỏng' để tự tính mức khấu trừ đền bù";

        LoadAssets();
    }

    private void LoadAssets()
    {
        using var db = new AppDbContext();
        var list = db.RoomAssets
            .Where(a => a.RoomId == _room.Id)
            .OrderBy(a => a.Id)
            .ToList();

        var damaged = list.Where(a => a.Condition == "Hư hỏng").ToList();
        DamagedCompensationTotal = damaged.Sum(a => a.CompensationValue * Math.Max(1, a.Quantity));
        DamagedSummary = string.Join(", ", damaged.Select(a => $"Hỏng {a.AssetName} ({a.CompensationValue:N0}đ)"));

        SummaryText.Text = damaged.Any()
            ? $"Tổng {list.Count} hạng mục · Phát hiện {damaged.Count} mục hư hỏng (Đề xuất khấu trừ: {DamagedCompensationTotal:N0}đ)"
            : $"Tổng {list.Count} hạng mục tài sản đang bàn giao tốt (Tổng giá trị: {list.Sum(a => a.CompensationValue * a.Quantity):N0}đ)";

        AssetsGrid.ItemsSource = list.Select((a, idx) => new
        {
            Index = idx + 1,
            a.Id,
            a.AssetName,
            a.Quantity,
            a.Condition,
            CompStr = $"{a.CompensationValue:N0}đ",
            Note = string.IsNullOrEmpty(a.Note) ? "—" : a.Note
        }).ToList();
    }

    private void AddAsset_Click(object? sender, RoutedEventArgs e)
    {
        string name = (AssetNameBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name)) return;
        int qty = int.TryParse(QtyBox.Text, out var q) && q > 0 ? q : 1;
        string cond = (ConditionCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Tốt";
        decimal comp = decimal.TryParse(CompValueBox.Text, out var c) && c >= 0 ? c : 0;
        string note = (NoteBox.Text ?? "").Trim();

        using var db = new AppDbContext();
        db.RoomAssets.Add(new RoomAsset
        {
            PropertyId = _property.Id,
            RoomId = _room.Id,
            AssetName = name,
            Quantity = qty,
            Condition = cond,
            CompensationValue = comp,
            Note = note,
            UpdatedAt = DateTime.Now
        });
        db.SaveChanges();
        AuditService.Log("Thêm tài sản phòng", $"P.{_room.Name}", $"{qty}x {name} ({cond} · {comp:N0}đ)", _property.Id);

        AssetNameBox.Text = "";
        NoteBox.Text = "";
        LoadAssets();
    }

    private void CycleCondition_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var a = db.RoomAssets.Find(id);
        if (a == null) return;

        a.Condition = a.Condition switch
        {
            "Tốt" => "Bình thường",
            "Bình thường" => "Trầy xước",
            "Trầy xước" => "Hư hỏng",
            _ => "Tốt"
        };
        a.UpdatedAt = DateTime.Now;
        db.SaveChanges();
        AuditService.Log("Cập nhật tình trạng tài sản", $"P.{_room.Name} · {a.AssetName}", $"Tình trạng mới: {a.Condition}", _property.Id);
        LoadAssets();
    }

    private void DeleteAsset_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not int id) return;
        using var db = new AppDbContext();
        var a = db.RoomAssets.Find(id);
        if (a == null) return;
        db.RoomAssets.Remove(a);
        db.SaveChanges();
        LoadAssets();
    }

    private void PrintHandoverA4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        using var db = new AppDbContext();
        var list = db.RoomAssets.Where(a => a.RoomId == _room.Id).OrderBy(a => a.Id).ToList();
        string tenant = string.IsNullOrEmpty(_tenantName)
            ? (db.Tenants.FirstOrDefault(t => t.RoomId == _room.Id && !t.IsDeleted)?.FullName ?? "................................")
            : _tenantName;

        var rows = new StringBuilder();
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            rows.AppendLine($"<tr><td style='text-align:center'>{i + 1}</td><td>{E(a.AssetName)}</td><td style='text-align:center'>{a.Quantity}</td><td>{E(a.Condition)}</td><td style='text-align:right'>{a.CompensationValue:N0}đ</td><td>{E(a.Note)}</td></tr>");
        }

        string html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Biên bản bàn giao tài sản Phòng {E(_room.Name)}</title>
<style>
  @page {{ size: A4; margin: 16mm 18mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 13.5px; line-height: 1.5; color: #111; }}
  .center {{ text-align: center; }}
  table {{ width: 100%; border-collapse: collapse; margin: 14px 0; }}
  th, td {{ border: 1px solid #333; padding: 6px 9px; }}
</style></head><body onload=""window.print()"">
  <div class=""center""><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/><u>Độc lập - Tự do - Hạnh phúc</u></div>
  <h2 class=""center"" style=""margin:12px 0 4px;"">BIÊN BẢN BÀN GIAO TÀI SẢN &amp; TRANG THIẾT BỊ PHÒNG</h2>
  <div class=""center"">Cơ sở: <b>{E(_property.Name)}</b> · Phòng: <b>{E(_room.Name)}</b> · Ngày lập: {DateTime.Now:dd/MM/yyyy}</div>
  <p>Đại diện <b>Bên giao (Chủ nhà): {E(_property.BankAccountHolder)}</b> và <b>Bên nhận (Người thuê): {E(tenant)}</b> cùng kiểm tra thực tế và xác nhận danh mục tài sản bàn giao tại Phòng {E(_room.Name)} như sau:</p>
  <table>
    <tr><th>STT</th><th>Tên tài sản / Trang thiết bị</th><th>SL</th><th>Tình trạng</th><th>Giá đền bù tham chiếu</th><th>Ghi chú</th></tr>
    {rows}
  </table>
  <p>Người thuê có trách nhiệm bảo quản tài sản trong suốt quá trình sử dụng. Khi trả phòng, hai bên căn cứ biên bản này để nghiệm thu và khấu trừ hư hỏng (nếu có, không tính hao mòn tự nhiên).</p>
  <div style=""margin-top:28px;display:flex;justify-content:space-between;text-align:center;"">
    <div style=""width:45%""><b>BÊN GIAO (CHỦ NHÀ)</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(_property.BankAccountHolder)}</b></div>
    <div style=""width:45%""><b>BÊN NHẬN (NGƯỜI THUÊ)</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(tenant)}</b></div>
  </div>
</body></html>";

        var safeRoom = string.Concat(_room.Name.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
        var path = Path.Combine(Path.GetTempPath(), $"BanGiaoTaiSan_P{safeRoom}_{DateTime.Now:yyyyMMddHHmm}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}


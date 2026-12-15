using System;
using System.Collections.Generic;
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

public partial class LegalFormsDialog : Window
{
    private readonly int _propertyId;
    private Property? _property;
    private string _ownerPhone = string.Empty;
    private readonly List<StaffMember> _staffList = new();
    private readonly List<M08Row> _m08Rows = new();
    private readonly List<Na17GuestRow> _na17Guests = new();
    private readonly List<ExistingGuestPick> _existingGuestPicks = new();
    private bool _ready;

    public LegalFormsDialog(int propertyId)
    {
        _propertyId = propertyId;
        InitializeComponent();
        LoadInitialData();
        _ready = true;
        Refresh01bSummary();
        RefreshM08Grid();
    }

    private void LoadInitialData()
    {
        using var db = new AppDbContext();
        _property = db.Properties.Find(_propertyId);
        if (_property == null) return;

        PropertyBadgeText.Text = _property.Name;

        var ownerStaff = db.StaffMembers
            .OrderBy(s => s.Id)
            .FirstOrDefault(s => s.Role == "Chủ nhà" || s.Role == "Quản lý")
            ?? db.StaffMembers.OrderBy(s => s.Id).FirstOrDefault();
        _ownerPhone = ownerStaff?.Phone ?? string.Empty;

        // Init Mẫu 01b default quarter
        int m = DateTime.Now.Month;
        int y = DateTime.Now.Year;
        int qIdx = m switch
        {
            12 => 0,
            1 or 2 => 0,
            3 or 4 or 5 => 1,
            6 or 7 or 8 => 2,
            _ => 3
        };
        Q01bQuarterCombo.SelectedIndex = qIdx;
        Q01bYearBox.Text = y.ToString();

        // Init Mẫu 08 defaults
        M08ScopeCombo.SelectedIndex = 0;
        M08FromPicker.SelectedDate = DateTime.Today.AddDays(-90);
        M08ToPicker.SelectedDate = DateTime.Today;

        // Init Mẫu 02 staff list
        _staffList.Clear();
        _staffList.AddRange(db.StaffMembers.OrderBy(s => s.Id).ToList());

        var staffLabels = new List<string> { "— Nhập thủ công / Tự khai —" };
        staffLabels.AddRange(_staffList.Select(s => $"{s.FullName} ({s.Role} · {s.Phone})"));
        M02StaffCombo.ItemsSource = staffLabels;
        if (_staffList.Count > 0)
        {
            M02StaffCombo.SelectedIndex = 1;
            ApplyStaffToM02(_staffList[0]);
        }
        else
        {
            M02StaffCombo.SelectedIndex = 0;
            M02FullNameBox.Text = _property.BankAccountHolder;
            M02CurrAddrBox.Text = _property.Address;
            M02PermAddrBox.Text = _property.Address;
            M02PhoneBox.Text = _ownerPhone;
        }

        // Init Mẫu NA17 host info & room picker
        Na17PropNameBox.Text = _property.Name;
        Na17PropAddrBox.Text = _property.Address;
        Na17HostNameBox.Text = !string.IsNullOrWhiteSpace(_property.BankAccountHolder)
            ? _property.BankAccountHolder
            : (ownerStaff?.FullName ?? "Chủ cơ sở");
        Na17FromDateBox.Text = DateTime.Today.ToString("dd/MM/yyyy");
        Na17ToDateBox.Text = DateTime.Today.AddDays(30).ToString("dd/MM/yyyy");
        Na17EntryDateBox.Text = DateTime.Today.ToString("dd/MM/yyyy");

        var rooms = db.Rooms
            .Where(r => r.PropertyId == _propertyId)
            .OrderBy(r => r.Name)
            .Select(r => r.Name)
            .ToList();
        if (rooms.Count == 0) rooms.Add("P.101");
        Na17RoomCombo.ItemsSource = rooms;
        Na17RoomCombo.SelectedIndex = 0;

        // Quick-pick existing guests (Tenants + active HourlyStays)
        _existingGuestPicks.Clear();
        var picks = new List<string> { "— Lấy nhanh từ khách đang thuê —" };
        var activeTenants = db.Tenants
            .Where(t => t.PropertyId == _propertyId && !t.IsDeleted)
            .OrderBy(t => t.RoomId)
            .ToList();
        foreach (var t in activeTenants)
        {
            var rName = t.Room?.Name ?? rooms.FirstOrDefault() ?? "—";
            var roomObj = db.Rooms.Find(t.RoomId);
            rName = roomObj?.Name ?? rName;
            _existingGuestPicks.Add(new ExistingGuestPick(
                t.FullName, t.Gender, t.DateOfBirth?.ToString("dd/MM/yyyy") ?? "",
                t.IdCardNumber, rName, t.MoveInDate.ToString("dd/MM/yyyy"),
                (t.TempResidenceExpiry ?? DateTime.Today.AddMonths(3)).ToString("dd/MM/yyyy")));
            picks.Add($"{rName} · {t.FullName} ({t.IdCardNumber})");
        }
        var activeHourly = db.HourlyStays
            .Where(h => h.PropertyId == _propertyId && h.Status == "Đang ở")
            .OrderByDescending(h => h.CheckInTime)
            .ToList();
        foreach (var h in activeHourly)
        {
            var roomObj = db.Rooms.Find(h.RoomId);
            var rName = roomObj?.Name ?? "—";
            _existingGuestPicks.Add(new ExistingGuestPick(
                h.GuestName, "Nam", "",
                h.IdCardNumber, rName, h.CheckInTime.ToString("dd/MM/yyyy"),
                DateTime.Today.AddDays(1).ToString("dd/MM/yyyy")));
            picks.Add($"{rName} (Giờ) · {h.GuestName} ({h.IdCardNumber})");
        }
        Na17PickExistingCombo.ItemsSource = picks;
        Na17PickExistingCombo.SelectedIndex = 0;
    }

    private void SelectTab_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || !int.TryParse(btn.Tag?.ToString(), out int tab)) return;

        TabBtn01b.Classes.Set("active", tab == 0);
        TabBtn08.Classes.Set("active", tab == 1);
        TabBtn02.Classes.Set("active", tab == 2);
        TabBtnNa17.Classes.Set("active", tab == 3);

        Panel01b.IsVisible = tab == 0;
        Panel08.IsVisible = tab == 1;
        Panel02.IsVisible = tab == 2;
        PanelNa17.IsVisible = tab == 3;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    // =========================================================================
    // TAB 0: MẪU SỐ 01b (BÁO CÁO ĐỊNH KỲ HÀNG QUÝ ANTT - NĐ 96/2016/NĐ-CP)
    // =========================================================================
    private void Q01bPeriod_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_ready) Refresh01bSummary();
    }

    private void Q01bYear_Changed(object? sender, TextChangedEventArgs e)
    {
        if (_ready) Refresh01bSummary();
    }

    private (DateTime from, DateTime to, string qLabel) Get01bQuarterRange()
    {
        int year = int.TryParse(Q01bYearBox.Text?.Trim(), out int y) && y >= 2000 && y <= 2100
            ? y : DateTime.Now.Year;
        int idx = Math.Clamp(Q01bQuarterCombo.SelectedIndex, 0, 3);
        return idx switch
        {
            0 => (new DateTime(year - 1, 12, 1), new DateTime(year, 2, DateTime.DaysInMonth(year, 2), 23, 59, 59), $"Quý I/{year} (từ 01/12/{year - 1} đến {DateTime.DaysInMonth(year, 2):00}/02/{year})"),
            1 => (new DateTime(year, 3, 1), new DateTime(year, 5, 31, 23, 59, 59), $"Quý II/{year} (từ 01/03/{year} đến 31/05/{year})"),
            2 => (new DateTime(year, 6, 1), new DateTime(year, 8, 31, 23, 59, 59), $"Quý III/{year} (từ 01/06/{year} đến 31/08/{year})"),
            _ => (new DateTime(year, 9, 1), new DateTime(year, 11, 30, 23, 59, 59), $"Quý IV/{year} (từ 01/09/{year} đến 30/11/{year})")
        };
    }

    private void Refresh01bSummary()
    {
        using var db = new AppDbContext();
        var (from, to, qLabel) = Get01bQuarterRange();
        int totalRooms = db.Rooms.Count(r => r.PropertyId == _propertyId);
        var activeTenants = db.Tenants.Where(t => t.PropertyId == _propertyId && !t.IsDeleted).ToList();
        var tIds = activeTenants.Select(t => t.Id).ToList();
        int roommatesCount = db.Roommates.Count(rm => tIds.Contains(rm.TenantId));
        int totalLongTerm = activeTenants.Count + roommatesCount;
        int registeredLongTerm = activeTenants.Count(t => t.TemporaryResidenceRegistered)
                                 + db.Roommates.Count(rm => tIds.Contains(rm.TenantId) && rm.TemporaryResidenceRegistered);
        int hourlyInQuarter = db.HourlyStays.Count(h => h.PropertyId == _propertyId && h.CheckInTime >= from && h.CheckInTime <= to);
        int activeStaff = db.StaffMembers.Count(s => s.IsActive);
        var checks = db.SafetyChecks.Where(c => c.PropertyId == _propertyId).ToList();
        int pcccPass = checks.Count(c => c.IsCompliant);

        Q01bLiveSummaryText.Text =
            $"Kỳ tổng hợp {qLabel}: Cơ sở có {totalRooms} phòng · {totalLongTerm} nhân khẩu lưu trú dài hạn (đã khai báo tạm trú {registeredLongTerm}/{totalLongTerm}) · " +
            $"{hourlyInQuarter} lượt khách lưu trú ngắn hạn/theo giờ trong quý · {activeStaff} nhân sự đang hoạt động · " +
            $"Tự kiểm tra PCCC & ANTT đạt {pcccPass}/{checks.Count} hạng mục.";
    }

    private string Build01bHtml(bool isWord)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        using var db = new AppDbContext();
        var prop = db.Properties.Find(_propertyId);
        if (prop == null) return string.Empty;

        var (from, to, qLabel) = Get01bQuarterRange();
        int totalRooms = db.Rooms.Count(r => r.PropertyId == _propertyId);
        var activeTenants = db.Tenants.Where(t => t.PropertyId == _propertyId && !t.IsDeleted).ToList();
        var tIds = activeTenants.Select(t => t.Id).ToList();
        var roommates = db.Roommates.Where(rm => tIds.Contains(rm.TenantId)).ToList();
        int totalLongTerm = activeTenants.Count + roommates.Count;
        int registeredCount = activeTenants.Count(t => t.TemporaryResidenceRegistered) + roommates.Count(rm => rm.TemporaryResidenceRegistered);
        int newTenantsQuarter = activeTenants.Count(t => t.MoveInDate >= from && t.MoveInDate <= to);
        int hourlyInQuarter = db.HourlyStays.Count(h => h.PropertyId == _propertyId && h.CheckInTime >= from && h.CheckInTime <= to);
        var staffList = db.StaffMembers.Where(s => s.IsActive).OrderBy(s => s.Id).ToList();
        var checks = db.SafetyChecks.Where(c => c.PropertyId == _propertyId).ToList();

        string wordAttrs = isWord
            ? @"xmlns:o=""urn:schemas-microsoft-com:office:office"" xmlns:w=""urn:schemas-microsoft-com:office:word"" xmlns=""http://www.w3.org/TR/REC-html40"""
            : @"lang=""vi""";
        string bodyOnload = isWord ? "" : @" onload=""window.print()""";

        var staffRows = new StringBuilder();
        int si = 1;
        foreach (var s in staffList)
        {
            staffRows.AppendLine($"<tr><td style='text-align:center'>{si++}</td><td>{E(s.FullName)}</td><td>{E(s.Role)}</td><td>{E(s.Phone)}</td><td>{E(s.AssignedProperties)}</td></tr>");
        }
        if (staffList.Count == 0)
        {
            staffRows.AppendLine($"<tr><td style='text-align:center'>1</td><td>{E(prop.BankAccountHolder)}</td><td>Chủ cơ sở</td><td>{E(_ownerPhone)}</td><td>{E(prop.Name)}</td></tr>");
        }

        return $@"<!DOCTYPE html><html {wordAttrs}><head><meta charset=""utf-8""/><title>Mẫu số 01b - Báo cáo định kỳ hàng quý ANTT</title>
<style>
  @page {{ size: A4; margin: 18mm 18mm 18mm 22mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 13pt; color: #000; line-height: 1.45; }}
  .head-grid {{ width: 100%; border-collapse: collapse; margin-bottom: 10px; }}
  .head-grid td {{ border: none; vertical-align: top; text-align: center; padding: 2px 4px; }}
  .title {{ text-align: center; margin: 12px 0 6px; }}
  .title h2 {{ margin: 0; font-size: 14pt; text-transform: uppercase; }}
  .sub {{ text-align: center; font-style: italic; margin-bottom: 14px; font-size: 12pt; }}
  .section-title {{ font-weight: bold; margin-top: 12px; margin-bottom: 4px; }}
  p {{ margin: 4px 0; text-align: justify; }}
  table.data {{ width: 100%; border-collapse: collapse; margin: 8px 0 12px; font-size: 11.5pt; }}
  table.data th, table.data td {{ border: 1px solid #000; padding: 5px 7px; text-align: left; }}
  table.data th {{ background: #f3f4f6; text-align: center; }}
  .sign-table {{ width: 100%; border-collapse: collapse; margin-top: 24px; }}
  .sign-table td {{ border: none; width: 50%; text-align: center; vertical-align: top; }}
</style></head><body{bodyOnload}>
  <table class=""head-grid"">
    <tr>
      <td style=""width:42%""><b>{E(prop.Name.ToUpperInvariant())}</b><br/>Số GCN ANTT: {E(string.IsNullOrWhiteSpace(Q01bGcnBox.Text) ? "...................." : Q01bGcnBox.Text)}</td>
      <td style=""width:58%""><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/><u><b>Độc lập - Tự do - Hạnh phúc</b></u><br/><span style=""font-size:11pt;font-style:italic"">Mẫu số 01b (NĐ 96/2016/NĐ-CP / ĐK13)</span></td>
    </tr>
  </table>

  <div style=""text-align:right;font-style:italic;margin:6px 0;"">.........., ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}</div>

  <div class=""title"">
    <h2>BÁO CÁO ĐỊNH KỲ HÀNG QUÝ</h2>
    <div style=""font-weight:bold;margin-top:3px;"">Về tình hình, kết quả thực hiện các quy định về an ninh, trật tự</div>
  </div>
  <div class=""sub"">Kỳ báo cáo: <b>{E(qLabel)}</b></div>

  <p><b>Kính gửi:</b> {E(Q01bPoliceUnitBox.Text)}</p>

  <div class=""section-title"">I. THÔNG TIN CHUNG VỀ CƠ SỞ KINH DOANH</div>
  <p>- Tên cơ sở kinh doanh: <b>{E(prop.Name)}</b></p>
  <p>- Địa chỉ trụ sở / kinh doanh: {E(prop.Address)}</p>
  <p>- Người chịu trách nhiệm về ANTT: <b>{E(prop.BankAccountHolder)}</b> · Điện thoại: {E(_ownerPhone)}</p>
  <p>- Ngành, nghề đầu tư kinh doanh có điều kiện về ANTT: Kinh doanh dịch vụ lưu trú (cho thuê trọ / nhà nghỉ).</p>
  <p>- Quy mô hiện tại: <b>{totalRooms}</b> phòng lưu trú; tổng số nhân sự đang làm việc: <b>{Math.Max(1, staffList.Count)}</b> người.</p>

  <div class=""section-title"">II. SỐ LIỆU TÌNH HÌNH LƯU TRÚ &amp; NHÂN SỰ TRONG QUÝ</div>
  <table class=""data"">
    <tr><th>STT</th><th>Chỉ tiêu thống kê trong kỳ</th><th>Số liệu</th><th>Ghi chú</th></tr>
    <tr><td style=""text-align:center"">1</td><td>Tổng số phòng kinh doanh lưu trú tại cơ sở</td><td style=""text-align:center""><b>{totalRooms}</b></td><td>Đang hoạt động</td></tr>
    <tr><td style=""text-align:center"">2</td><td>Số nhân khẩu lưu trú dài hạn cuối kỳ (người thuê + ở cùng)</td><td style=""text-align:center""><b>{totalLongTerm}</b></td><td>Đã khai báo tạm trú: {registeredCount}/{totalLongTerm}</td></tr>
    <tr><td style=""text-align:center"">3</td><td>Số khách thuê mới tiếp nhận dài hạn trong quý</td><td style=""text-align:center""><b>{newTenantsQuarter}</b></td><td>Đã lập hợp đồng &amp; lưu thông tin CCCD</td></tr>
    <tr><td style=""text-align:center"">4</td><td>Số lượt khách lưu trú ngắn hạn (theo giờ / qua đêm / ngày) trong quý</td><td style=""text-align:center""><b>{hourlyInQuarter}</b></td><td>Ghi nhận đầy đủ tại Sổ Mẫu 08</td></tr>
    <tr><td style=""text-align:center"">5</td><td>Số hạng mục tự kiểm tra PCCC &amp; ANTT đạt yêu cầu</td><td style=""text-align:center""><b>{checks.Count(c => c.IsCompliant)}/{checks.Count}</b></td><td>Theo biên bản tự kiểm tra định kỳ</td></tr>
  </table>

  <p><b>Danh sách nhân sự quản lý, phục vụ tại cơ sở:</b></p>
  <table class=""data"">
    <tr><th>STT</th><th>Họ và tên</th><th>Chức vụ / Nhiệm vụ</th><th>Số điện thoại</th><th>Phạm vi phụ trách</th></tr>
    {staffRows}
  </table>

  <div class=""section-title"">III. TÌNH HÌNH THỰC HIỆN QUY ĐỊNH VỀ AN NINH, TRẬT TỰ</div>
  <p><b>1. Thay đổi so với kỳ báo cáo trước:</b> {E(Q01bChangesBox.Text)}</p>
  <p><b>2. Vụ việc liên quan đến ANTT, cháy nổ, tệ nạn xã hội:</b> {E(Q01bIncidentsBox.Text)}</p>
  <p><b>3. Kết quả chấp hành &amp; Kiến nghị, đề xuất:</b> {E(Q01bProposalsBox.Text)}</p>

  <p style=""margin-top:10px;"">Cơ sở xin báo cáo đầy đủ, trung thực và chịu trách nhiệm trước pháp luật về các nội dung nêu trên.</p>

  <table class=""sign-table"">
    <tr>
      <td><b>Nơi nhận:</b><br/>- Như trên;<br/>- Lưu hồ sơ cơ sở.</td>
      <td><b>NGƯỜI ĐỨNG ĐẦU CƠ SỞ</b><br/><i>(Ký, ghi rõ họ tên, đóng dấu nếu có)</i><br/><br/><br/><br/><b>{E(prop.BankAccountHolder)}</b></td>
    </tr>
  </table>
</body></html>";
    }

    private void Print01bA4_Click(object? sender, RoutedEventArgs e)
    {
        var html = Build01bHtml(isWord: false);
        if (string.IsNullOrEmpty(html)) return;
        var path = Path.Combine(Path.GetTempPath(), $"Mau01b_BaoCaoQuy_{DateTime.Now:yyyyMMddHHmmss}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        AuditService.Log("Xuất biểu mẫu", "Mẫu 01b", $"In báo cáo quý ANTT cho {_property?.Name}", _propertyId);
        StatusText.Text = "Đã mở Mẫu 01b (A4) sẵn sàng in / lưu PDF.";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void Export01bWord_Click(object? sender, RoutedEventArgs e)
    {
        var html = Build01bHtml(isWord: true);
        if (string.IsNullOrEmpty(html)) return;
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"Mau01b_BaoCaoQuy_ANTT_{DateTime.Now:yyyyMMdd}.doc");
        File.WriteAllText(path, html, Encoding.UTF8);
        AuditService.Log("Xuất biểu mẫu", "Mẫu 01b Word", $"Xuất {Path.GetFileName(path)}", _propertyId);
        StatusText.Text = $"Đã xuất file Word: {Path.GetFileName(path)} (Desktop)";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    // =========================================================================
    // TAB 1: MẪU SỐ 08 (SỔ QUẢN LÝ KINH DOANH DỊCH VỤ LƯU TRÚ)
    // =========================================================================
    private void M08Filter_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_ready) RefreshM08Grid();
    }

    private void M08DateCheck_Changed(object? sender, RoutedEventArgs e)
    {
        bool enabled = M08UseDateFilterCheck.IsChecked == true;
        M08FromPicker.IsEnabled = enabled;
        M08ToPicker.IsEnabled = enabled;
        if (_ready) RefreshM08Grid();
    }

    private void M08Date_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_ready) RefreshM08Grid();
    }

    private void RefreshM08Grid()
    {
        _m08Rows.Clear();
        using var db = new AppDbContext();
        var roomMap = db.Rooms.Where(r => r.PropertyId == _propertyId).ToDictionary(r => r.Id, r => r.Name);

        int scope = M08ScopeCombo.SelectedIndex; // 0: All, 1: Active only, 2: Long-term only, 3: Hourly only
        bool useDate = M08UseDateFilterCheck.IsChecked == true;
        DateTime fromDate = M08FromPicker.SelectedDate?.Date ?? DateTime.MinValue;
        DateTime toDate = (M08ToPicker.SelectedDate?.Date ?? DateTime.MaxValue).AddDays(1).AddTicks(-1);

        var items = new List<(DateTime sortAt, M08Row row)>();

        if (scope != 3) // Include long-term Tenants + Roommates
        {
            var tenantsQuery = db.Tenants.Where(t => t.PropertyId == _propertyId);
            if (scope == 1) tenantsQuery = tenantsQuery.Where(t => !t.IsDeleted);
            var tenants = tenantsQuery.ToList();
            var tIds = tenants.Select(t => t.Id).ToList();
            var roommates = db.Roommates.Where(rm => tIds.Contains(rm.TenantId)).ToList();

            foreach (var t in tenants)
            {
                if (useDate && (t.MoveInDate < fromDate || t.MoveInDate > toDate)) continue;
                string rName = t.RoomId is int tid && roomMap.TryGetValue(tid, out var rn) ? rn : "—";
                string statusOut = t.IsDeleted ? "Đã trả phòng" : "Đang lưu trú";
                items.Add((t.MoveInDate, new M08Row
                {
                    FullName = t.FullName,
                    DobStr = t.DateOfBirth?.ToString("dd/MM/yyyy") ?? "—",
                    Gender = string.IsNullOrWhiteSpace(t.Gender) ? "—" : t.Gender,
                    Nationality = "Việt Nam",
                    IdCard = string.IsNullOrWhiteSpace(t.IdCardNumber) ? "—" : t.IdCardNumber,
                    Address = string.IsNullOrWhiteSpace(t.PermanentAddress) ? "—" : t.PermanentAddress,
                    RoomName = rName,
                    CheckInStr = t.MoveInDate.ToString("dd/MM/yyyy"),
                    CheckOutStr = statusOut,
                    Note = t.TemporaryResidenceRegistered ? "Thuê tháng (Đã ĐK tạm trú)" : "Thuê tháng (Chưa ĐK)"
                }));

                foreach (var rm in roommates.Where(x => x.TenantId == t.Id))
                {
                    items.Add((t.MoveInDate, new M08Row
                    {
                        FullName = rm.FullName,
                        DobStr = rm.DateOfBirth?.ToString("dd/MM/yyyy") ?? "—",
                        Gender = string.IsNullOrWhiteSpace(rm.Gender) ? "—" : rm.Gender,
                        Nationality = "Việt Nam",
                        IdCard = string.IsNullOrWhiteSpace(rm.IdCardNumber) ? "—" : rm.IdCardNumber,
                        Address = string.IsNullOrWhiteSpace(rm.PermanentAddress) ? "—" : rm.PermanentAddress,
                        RoomName = rName,
                        CheckInStr = t.MoveInDate.ToString("dd/MM/yyyy"),
                        CheckOutStr = statusOut,
                        Note = $"Ở cùng ({rm.Relationship})"
                    }));
                }
            }
        }

        if (scope != 2) // Include HourlyStays
        {
            var hourlyQuery = db.HourlyStays.Where(h => h.PropertyId == _propertyId);
            if (scope == 1) hourlyQuery = hourlyQuery.Where(h => h.Status == "Đang ở");
            foreach (var h in hourlyQuery.ToList())
            {
                if (useDate && (h.CheckInTime < fromDate || h.CheckInTime > toDate)) continue;
                string rName = roomMap.TryGetValue(h.RoomId, out var rn) ? rn : "—";
                items.Add((h.CheckInTime, new M08Row
                {
                    FullName = h.GuestName,
                    DobStr = "—",
                    Gender = "—",
                    Nationality = "Việt Nam",
                    IdCard = string.IsNullOrWhiteSpace(h.IdCardNumber) ? "—" : h.IdCardNumber,
                    Address = string.IsNullOrWhiteSpace(h.Note) ? "Khách lưu trú ngắn hạn" : h.Note,
                    RoomName = rName,
                    CheckInStr = h.CheckInTime.ToString("dd/MM/yyyy HH:mm"),
                    CheckOutStr = h.CheckOutTime?.ToString("dd/MM/yyyy HH:mm") ?? "Đang lưu trú",
                    Note = $"Lưu trú {h.StayType}"
                }));
            }
        }

        int idx = 1;
        foreach (var item in items.OrderByDescending(x => x.sortAt))
        {
            item.row.Index = idx++;
            _m08Rows.Add(item.row);
        }

        M08PreviewGrid.ItemsSource = null;
        M08PreviewGrid.ItemsSource = _m08Rows;
        M08CountText.Text = $"{_m08Rows.Count} lượt lưu trú khớp điều kiện";
    }

    private void Export08Csv_Click(object? sender, RoutedEventArgs e)
    {
        if (_m08Rows.Count == 0)
        {
            StatusText.Text = "Không có dữ liệu lưu trú nào để xuất Sổ Mẫu 08.";
            return;
        }
        var sb = new StringBuilder();
        sb.AppendLine("STT,HO_VA_TEN,NGAY_SINH,GIOI_TINH,QUOC_TICH,SO_CCCD_HO_CHIEU,DIA_CHI_THUONG_TRU_NGHE_NGHIEP,PHONG_SO,NGAY_GIO_DEN,NGAY_GIO_DI,GHI_CHU");
        foreach (var r in _m08Rows)
        {
            sb.AppendLine($"{r.Index},{CsvCell(r.FullName)},{CsvCell(r.DobStr)},{CsvCell(r.Gender)},{CsvCell(r.Nationality)},{CsvCell("'" + r.IdCard)},{CsvCell(r.Address)},{CsvCell(r.RoomName)},{CsvCell(r.CheckInStr)},{CsvCell(r.CheckOutStr)},{CsvCell(r.Note)}");
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"Mau08_SoQuanLyLuuTru_{DateTime.Now:yyyyMMdd}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        AuditService.Log("Xuất biểu mẫu", "Mẫu 08 CSV", $"Xuất {_m08Rows.Count} dòng ra {Path.GetFileName(path)}", _propertyId);
        StatusText.Text = $"Đã xuất Sổ Mẫu 08: {Path.GetFileName(path)} (Desktop)";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void Print08A4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        var trs = new StringBuilder();
        foreach (var r in _m08Rows)
        {
            trs.AppendLine($"<tr><td style='text-align:center'>{r.Index}</td><td><b>{E(r.FullName)}</b></td><td style='text-align:center'>{E(r.DobStr)}</td><td style='text-align:center'>{E(r.Gender)}</td><td style='text-align:center'>{E(r.Nationality)}</td><td>{E(r.IdCard)}</td><td>{E(r.Address)}</td><td style='text-align:center'>{E(r.RoomName)}</td><td>{E(r.CheckInStr)}</td><td>{E(r.CheckOutStr)}</td><td>{E(r.Note)}</td></tr>");
        }

        var html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Mẫu số 08 - Sổ quản lý kinh doanh dịch vụ lưu trú</title>
<style>
  @page {{ size: A4 landscape; margin: 10mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 11pt; color: #000; }}
  .center {{ text-align: center; }}
  table {{ width: 100%; border-collapse: collapse; margin-top: 8px; }}
  th, td {{ border: 1px solid #000; padding: 4px 5px; text-align: left; font-size: 10pt; }}
  th {{ background: #f3f4f6; text-align: center; }}
</style></head><body onload=""window.print()"">
  <div style=""display:flex;justify-content:space-between;"">
    <div><b>{E(_property?.Name.ToUpperInvariant())}</b><br/>Đ/c: {E(_property?.Address)}</div>
    <div class=""center""><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/><u>Độc lập - Tự do - Hạnh phúc</u><br/><i style=""font-size:10pt"">Mẫu số 08 (NĐ 96/2016/NĐ-CP / ĐK26)</i></div>
  </div>
  <h2 class=""center"" style=""margin:10px 0 4px;"">SỔ QUẢN LÝ KINH DOANH DỊCH VỤ LƯU TRÚ</h2>
  <div class=""center"" style=""font-style:italic;margin-bottom:6px;"">Ngày xuất sổ: {DateTime.Now:dd/MM/yyyy HH:mm} · Tổng cộng: {_m08Rows.Count} lượt lưu trú</div>
  <table>
    <tr>
      <th>STT</th><th>Họ và tên khách</th><th>Ngày sinh</th><th>Giới</th><th>Quốc tịch</th>
      <th>Số CCCD / CMND / Hộ chiếu</th><th>Nghề nghiệp / Địa chỉ thường trú</th><th>Phòng</th>
      <th>Ngày, giờ đến</th><th>Ngày, giờ đi</th><th>Ghi chú</th>
    </tr>
    {trs}
  </table>
  <div style=""margin-top:18px;text-align:right;padding-right:40px;"">
    <b>CHỦ CƠ SỞ / NGƯỜI QUẢN LÝ LƯU TRÚ</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(_property?.BankAccountHolder)}</b>
  </div>
</body></html>";

        var path = Path.Combine(Path.GetTempPath(), $"Mau08_SoLuuTru_{DateTime.Now:yyyyMMddHHmmss}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        AuditService.Log("Xuất biểu mẫu", "Mẫu 08 A4", $"In Sổ quản lý lưu trú ({_m08Rows.Count} lượt)", _propertyId);
        StatusText.Text = "Đã mở Sổ Mẫu 08 (A4 ngang) sẵn sàng in.";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    // =========================================================================
    // TAB 2: MẪU SỐ 02 (BẢN KHAI LÝ LỊCH & DANH SÁCH NHÂN SỰ)
    // =========================================================================
    private void M02StaffCombo_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        int idx = M02StaffCombo.SelectedIndex;
        if (idx <= 0 || idx - 1 >= _staffList.Count) return;
        ApplyStaffToM02(_staffList[idx - 1]);
    }

    private void ApplyStaffToM02(StaffMember s)
    {
        M02FullNameBox.Text = s.FullName;
        M02RoleBox.Text = s.Role;
        M02PhoneBox.Text = s.Phone;
        if (string.IsNullOrWhiteSpace(M02CurrAddrBox.Text))
            M02CurrAddrBox.Text = _property?.Address ?? string.Empty;
        if (string.IsNullOrWhiteSpace(M02WorkHistoryBox.Text))
            M02WorkHistoryBox.Text = $"{DateTime.Now.Year} - nay | {_property?.Name ?? "Cơ sở lưu trú"} | {s.Role}";
    }

    private void Print02A4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        var workRows = new StringBuilder();
        foreach (var raw in (M02WorkHistoryBox.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = raw.Split('|');
            string p0 = parts.Length > 0 ? parts[0].Trim() : raw.Trim();
            string p1 = parts.Length > 1 ? parts[1].Trim() : "";
            string p2 = parts.Length > 2 ? parts[2].Trim() : "";
            workRows.AppendLine($"<tr><td>{E(p0)}</td><td>{E(p1)}</td><td>{E(p2)}</td></tr>");
        }
        if (workRows.Length == 0)
            workRows.AppendLine("<tr><td>&nbsp;</td><td></td><td></td></tr><tr><td>&nbsp;</td><td></td><td></td></tr>");

        var famRows = new StringBuilder();
        foreach (var raw in (M02FamilyBox.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = raw.Split('|');
            string p0 = parts.Length > 0 ? parts[0].Trim() : raw.Trim();
            string p1 = parts.Length > 1 ? parts[1].Trim() : "";
            string p2 = parts.Length > 2 ? parts[2].Trim() : "";
            string p3 = parts.Length > 3 ? parts[3].Trim() : "";
            famRows.AppendLine($"<tr><td>{E(p0)}</td><td>{E(p1)}</td><td style='text-align:center'>{E(p2)}</td><td>{E(p3)}</td></tr>");
        }
        if (famRows.Length == 0)
            famRows.AppendLine("<tr><td>&nbsp;</td><td></td><td></td><td></td></tr><tr><td>&nbsp;</td><td></td><td></td><td></td></tr>");

        string gender = (M02GenderCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Nam";
        string fullNameUpper = (M02FullNameBox.Text ?? "").Trim().ToUpperInvariant();

        var html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Mẫu số 02 - Bản khai lý lịch</title>
<style>
  @page {{ size: A4; margin: 16mm 18mm 16mm 20mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 12.5pt; color: #000; line-height: 1.45; }}
  .center {{ text-align: center; }}
  .photo-box {{ width: 34mm; height: 46mm; border: 1px solid #000; display: flex; align-items: center; justify-content: center; text-align: center; font-size: 10pt; }}
  table.data {{ width: 100%; border-collapse: collapse; margin: 6px 0 10px; font-size: 11.5pt; }}
  table.data th, table.data td {{ border: 1px solid #000; padding: 5px 6px; text-align: left; }}
  table.data th {{ background: #f3f4f6; text-align: center; }}
  p {{ margin: 4px 0; }}
</style></head><body onload=""window.print()"">
  <div class=""center"">
    <b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/>
    <u><b>Độc lập - Tự do - Hạnh phúc</b></u><br/>
    <span style=""font-size:10.5pt;font-style:italic;"">Mẫu số 02 (Ban hành kèm theo Nghị định số 96/2016/NĐ-CP)</span>
  </div>

  <div style=""display:flex;align-items:flex-start;margin-top:12px;gap:16px;"">
    <div class=""photo-box"">Ảnh 4x6<br/>(Đóng dấu giáp lai)</div>
    <div style=""flex:1;text-align:center;padding-top:14px;"">
      <h2 style=""margin:0;font-size:15pt;"">BẢN KHAI LÝ LỊCH</h2>
      <div style=""font-style:italic;margin-top:4px;"">(Dùng cho người đứng đầu, nhân sự làm việc tại cơ sở đầu tư kinh doanh có điều kiện về ANTT)</div>
    </div>
  </div>

  <p style=""margin-top:10px;""><b>1. Họ và tên (chữ in hoa):</b> {E(fullNameUpper)} &nbsp;&nbsp;&nbsp;&nbsp; <b>Giới tính:</b> {E(gender)}</p>
  <p><b>2. Tên gọi khác (nếu có):</b> {E(M02AliasBox.Text)}</p>
  <p><b>3. Sinh ngày:</b> {E(M02DobBox.Text)} &nbsp;&nbsp;&nbsp;&nbsp; <b>Nơi sinh:</b> {E(M02BirthPlaceBox.Text)}</p>
  <p><b>4. Quốc tịch:</b> Việt Nam &nbsp;&nbsp;&nbsp;&nbsp; <b>Dân tộc:</b> Kinh &nbsp;&nbsp;&nbsp;&nbsp; <b>Tôn giáo:</b> Không</p>
  <p><b>5. Số CCCD / Định danh cá nhân:</b> {E(M02CccdBox.Text)} &nbsp;&nbsp; <b>Cấp ngày/Nơi cấp:</b> {E(M02CccdIssueBox.Text)}</p>
  <p><b>6. Số điện thoại liên hệ:</b> {E(M02PhoneBox.Text)} &nbsp;&nbsp; <b>Trình độ học vấn:</b> {E(M02EduBox.Text)}</p>
  <p><b>7. Quê quán:</b> {E(M02HometownBox.Text)}</p>
  <p><b>8. Nơi đăng ký thường trú:</b> {E(M02PermAddrBox.Text)}</p>
  <p><b>9. Chỗ ở hiện nay:</b> {E(M02CurrAddrBox.Text)}</p>
  <p><b>10. Chức vụ / Nhiệm vụ tại cơ sở ({E(_property?.Name)}):</b> {E(M02RoleBox.Text)}</p>

  <p style=""margin-top:8px;""><b>11. Tóm tắt quá trình học tập, công tác (từ năm 18 tuổi đến nay):</b></p>
  <table class=""data"">
    <tr><th style=""width:24%"">Từ tháng/năm đến tháng/năm</th><th>Làm gì, ở đâu</th><th style=""width:24%"">Chức vụ</th></tr>
    {workRows}
  </table>

  <p><b>12. Quan hệ gia đình (Bố, Mẹ đẻ; Vợ/Chồng; Con):</b></p>
  <table class=""data"">
    <tr><th style=""width:16%"">Quan hệ</th><th style=""width:28%"">Họ và tên</th><th style=""width:12%"">Năm sinh</th><th>Nghề nghiệp, nơi ở hiện nay</th></tr>
    {famRows}
  </table>

  <p><b>13. Tiền án, tiền sự:</b> {E(M02CriminalBox.Text)}</p>
  <p style=""margin-top:8px;""><i>Tôi xin cam đoan những lời khai trên đây là đúng sự thật, nếu sai tôi xin chịu hoàn toàn trách nhiệm trước pháp luật.</i></p>

  <table style=""width:100%;margin-top:18px;border-collapse:collapse;"">
    <tr>
      <td style=""width:50%;text-align:center;vertical-align:top;"">
        <b>XÁC NHẬN CỦA UBND XÃ, PHƯỜNG, THỊ TRẤN</b><br/><i>(Xác nhận chữ ký &amp; nơi cư trú)</i>
      </td>
      <td style=""width:50%;text-align:center;vertical-align:top;"">
        <i>.........., ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}</i><br/>
        <b>NGƯỜI KHAI LÝ LỊCH</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><br/>
        <b>{E(M02FullNameBox.Text)}</b>
      </td>
    </tr>
  </table>
</body></html>";

        var path = Path.Combine(Path.GetTempPath(), $"Mau02_BanKhaiLyLich_{DateTime.Now:yyyyMMddHHmmss}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        AuditService.Log("Xuất biểu mẫu", "Mẫu 02 A4", $"In bản khai lý lịch của {M02FullNameBox.Text}", _propertyId);
        StatusText.Text = "Đã mở Bản khai lý lịch (Mẫu 02 - A4) sẵn sàng in.";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void PrintStaffListA4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        var trs = new StringBuilder();
        int i = 1;
        foreach (var s in _staffList)
        {
            trs.AppendLine($"<tr><td style='text-align:center'>{i++}</td><td><b>{E(s.FullName)}</b></td><td>{E(s.Role)}</td><td>{E(s.Phone)}</td><td>{E(s.AssignedProperties)}</td><td style='text-align:center'>{(s.IsActive ? "Đang làm việc" : "Đã nghỉ")}</td></tr>");
        }

        var html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Danh sách nhân sự cơ sở lưu trú</title>
<style>
  @page {{ size: A4; margin: 16mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 12pt; color: #000; }}
  .center {{ text-align: center; }}
  table {{ width: 100%; border-collapse: collapse; margin-top: 12px; }}
  th, td {{ border: 1px solid #000; padding: 6px 8px; text-align: left; }}
  th {{ background: #f3f4f6; text-align: center; }}
</style></head><body onload=""window.print()"">
  <div class=""center""><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/><u>Độc lập - Tự do - Hạnh phúc</u></div>
  <h2 class=""center"" style=""margin:12px 0 4px;"">DANH SÁCH NHÂN SỰ LÀM VIỆC TẠI CƠ SỞ LƯU TRÚ</h2>
  <div class=""center"">Cơ sở: <b>{E(_property?.Name)}</b> · Địa chỉ: {E(_property?.Address)} · Ngày lập: {DateTime.Now:dd/MM/yyyy}</div>
  <table>
    <tr><th>STT</th><th>Họ và tên</th><th>Chức vụ / Vai trò</th><th>Số điện thoại</th><th>Cơ sở phụ trách</th><th>Trạng thái</th></tr>
    {trs}
  </table>
  <div style=""margin-top:22px;text-align:right;padding-right:36px;"">
    <b>NGƯỜI ĐỨNG ĐẦU CƠ SỞ</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(_property?.BankAccountHolder)}</b>
  </div>
</body></html>";

        var path = Path.Combine(Path.GetTempPath(), $"DanhSachNhanSu_{DateTime.Now:yyyyMMddHHmmss}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        AuditService.Log("Xuất biểu mẫu", "Danh sách nhân sự A4", $"In {_staffList.Count} nhân sự", _propertyId);
        StatusText.Text = "Đã mở Danh sách nhân sự cơ sở (A4) sẵn sàng in.";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void ExportStaffCsv_Click(object? sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("STT,HO_VA_TEN,CHUC_VU,SO_DIEN_THOAI,CO_SO_PHU_TRACH,TRANG_THAI");
        int i = 1;
        foreach (var s in _staffList)
        {
            sb.AppendLine($"{i++},{CsvCell(s.FullName)},{CsvCell(s.Role)},{CsvCell("'" + s.Phone)},{CsvCell(s.AssignedProperties)},{CsvCell(s.IsActive ? "Đang làm việc" : "Đã nghỉ")}");
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"DanhSachNhanSu_{DateTime.Now:yyyyMMdd}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        AuditService.Log("Xuất biểu mẫu", "Danh sách nhân sự CSV", $"Xuất {Path.GetFileName(path)}", _propertyId);
        StatusText.Text = $"Đã xuất Danh sách nhân sự: {Path.GetFileName(path)} (Desktop)";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    // =========================================================================
    // TAB 3: MẪU NA17 (PHIẾU KHAI BÁO TẠM TRÚ CHO NGƯỜI NƯỚC NGOÀI)
    // =========================================================================
    private void Na17PickExisting_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        int idx = Na17PickExistingCombo.SelectedIndex;
        if (idx <= 0 || idx - 1 >= _existingGuestPicks.Count) return;
        var g = _existingGuestPicks[idx - 1];
        Na17FullNameBox.Text = g.FullName;
        Na17GenderCombo.SelectedIndex = g.Gender.Contains("Nữ", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        Na17DobBox.Text = g.Dob;
        Na17PassportNoBox.Text = g.IdCard;
        Na17FromDateBox.Text = g.FromDate;
        Na17ToDateBox.Text = g.ToDate;
        if (Na17RoomCombo.ItemsSource is IEnumerable<string> rooms)
        {
            int rIdx = rooms.ToList().FindIndex(r => r == g.RoomName);
            if (rIdx >= 0) Na17RoomCombo.SelectedIndex = rIdx;
        }
    }

    private Na17GuestRow? BuildNa17RowFromInputs()
    {
        string name = (Na17FullNameBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return null;

        string gender = (Na17GenderCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Nam";
        string docType = (Na17DocTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Hộ chiếu phổ thông";
        string room = Na17RoomCombo.SelectedItem?.ToString() ?? "—";
        string entryDate = (Na17EntryDateBox.Text ?? "").Trim();
        string entryPort = (Na17EntryPortBox.Text ?? "").Trim();

        return new Na17GuestRow
        {
            FullName = name,
            Gender = gender,
            Dob = (Na17DobBox.Text ?? "").Trim(),
            Nationality = string.IsNullOrWhiteSpace(Na17NationalityBox.Text) ? "Nước ngoài" : Na17NationalityBox.Text.Trim(),
            DocType = docType,
            PassportNo = (Na17PassportNoBox.Text ?? "").Trim(),
            VisaInfo = (Na17VisaBox.Text ?? "").Trim(),
            EntryDate = entryDate,
            EntryPort = entryPort,
            Purpose = (Na17PurposeBox.Text ?? "").Trim(),
            FromDate = (Na17FromDateBox.Text ?? "").Trim(),
            ToDate = (Na17ToDateBox.Text ?? "").Trim(),
            RoomName = room
        };
    }

    private void AddNa17Guest_Click(object? sender, RoutedEventArgs e)
    {
        var row = BuildNa17RowFromInputs();
        if (row == null)
        {
            StatusText.Text = "Vui lòng nhập Họ và tên khách nước ngoài trước khi thêm vào phiếu NA17.";
            return;
        }
        row.Index = _na17Guests.Count + 1;
        _na17Guests.Add(row);
        RefreshNa17Grid();

        Na17FullNameBox.Text = string.Empty;
        Na17PassportNoBox.Text = string.Empty;
        Na17VisaBox.Text = string.Empty;
        StatusText.Text = $"Đã thêm {row.FullName} vào danh sách phiếu khai báo NA17.";
    }

    private void RemoveNa17Guest_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is Na17GuestRow row)
        {
            _na17Guests.Remove(row);
            for (int i = 0; i < _na17Guests.Count; i++) _na17Guests[i].Index = i + 1;
            RefreshNa17Grid();
        }
    }

    private void RefreshNa17Grid()
    {
        Na17Grid.ItemsSource = null;
        Na17Grid.ItemsSource = _na17Guests;
    }

    private List<Na17GuestRow> GetEffectiveNa17Guests()
    {
        if (_na17Guests.Count > 0) return _na17Guests;
        var current = BuildNa17RowFromInputs();
        if (current != null)
        {
            current.Index = 1;
            return new List<Na17GuestRow> { current };
        }
        return new List<Na17GuestRow>();
    }

    private void PrintNa17A4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        var guests = GetEffectiveNa17Guests();
        if (guests.Count == 0)
        {
            StatusText.Text = "Vui lòng nhập thông tin ít nhất 1 người nước ngoài để in Phiếu NA17.";
            return;
        }

        var trs = new StringBuilder();
        foreach (var g in guests)
        {
            trs.AppendLine($@"<tr>
              <td style='text-align:center'>{g.Index}</td>
              <td><b>{E(g.FullName)}</b></td>
              <td style='text-align:center'>{E(g.Gender)}</td>
              <td style='text-align:center'>{E(g.Dob)}</td>
              <td style='text-align:center'>{E(g.Nationality)}</td>
              <td>{E(g.DocType)}<br/><b>{E(g.PassportNo)}</b></td>
              <td>{E(g.VisaInfo)}</td>
              <td>Ngày: {E(g.EntryDate)}<br/>CK: {E(g.EntryPort)}</td>
              <td>{E(g.Purpose)}</td>
              <td>Từ: {E(g.FromDate)}<br/>Đến: {E(g.ToDate)}</td>
              <td style='text-align:center'>{E(g.RoomName)}</td>
            </tr>");
        }

        var html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Mẫu NA17 - Phiếu khai báo tạm trú cho người nước ngoài</title>
<style>
  @page {{ size: A4 landscape; margin: 12mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 11pt; color: #000; line-height: 1.35; }}
  .center {{ text-align: center; }}
  table.data {{ width: 100%; border-collapse: collapse; margin-top: 8px; }}
  table.data th, table.data td {{ border: 1px solid #000; padding: 4px 5px; text-align: left; font-size: 9.8pt; }}
  table.data th {{ background: #f3f4f6; text-align: center; }}
</style></head><body onload=""window.print()"">
  <table style=""width:100%;border-collapse:collapse;"">
    <tr>
      <td style=""width:32%;vertical-align:top;"">
        <b>Mẫu NA17</b><br/>
        <i>(Ban hành kèm theo Thông tư số 04/2015/TT-BCA ngày 05/01/2015 của Bộ Công an)</i>
      </td>
      <td style=""width:68%;text-align:center;vertical-align:top;"">
        <b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/>
        <u><b>Độc lập - Tự do - Hạnh phúc</b></u>
      </td>
    </tr>
  </table>

  <h2 class=""center"" style=""margin:10px 0 4px;font-size:14pt;"">PHIẾU KHAI BÁO TẠM TRÚ CHO NGƯỜI NƯỚC NGOÀI</h2>
  <div class=""center"" style=""margin-bottom:8px;""><b>Kính gửi:</b> {E(Na17PoliceUnitBox.Text)}</div>

  <div style=""margin-bottom:6px;"">
    - Tên cơ sở lưu trú: <b>{E(Na17PropNameBox.Text)}</b> &nbsp;&nbsp;&nbsp;
    - Địa chỉ: {E(Na17PropAddrBox.Text)} &nbsp;&nbsp;&nbsp;
    - Người đại diện / SĐT: <b>{E(Na17HostNameBox.Text)}</b> ({E(_ownerPhone)})
  </div>

  <table class=""data"">
    <tr>
      <th>STT</th>
      <th>Họ và tên<br/><i>(Chữ in)</i></th>
      <th>Giới tính</th>
      <th>Ngày sinh</th>
      <th>Quốc tịch</th>
      <th>Loại &amp; Số hộ chiếu / Giấy tờ có giá trị thay HC</th>
      <th>Thị thực / Thẻ tạm trú / Miễn thị thực</th>
      <th>Ngày nhập cảnh &amp; Cửa khẩu</th>
      <th>Mục đích nhập cảnh</th>
      <th>Thời gian tạm trú</th>
      <th>Phòng</th>
    </tr>
    {trs}
  </table>

  <table style=""width:100%;margin-top:18px;border-collapse:collapse;"">
    <tr>
      <td style=""width:50%;text-align:center;vertical-align:top;"">
        <b>XÁC NHẬN CỦA CƠ QUAN CÔNG AN TIẾP NHẬN</b><br/>
        <i>(Ngày ..... tháng ..... năm ..... - Ký, ghi rõ họ tên, đóng dấu)</i>
      </td>
      <td style=""width:50%;text-align:center;vertical-align:top;"">
        <i>.........., ngày {DateTime.Now:dd} tháng {DateTime.Now:MM} năm {DateTime.Now:yyyy}</i><br/>
        <b>NGƯỜI KHAI BÁO TẠM TRÚ</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/>
        <b>{E(Na17HostNameBox.Text)}</b>
      </td>
    </tr>
  </table>
</body></html>";

        var path = Path.Combine(Path.GetTempPath(), $"MauNA17_TamTruNuocNgoai_{DateTime.Now:yyyyMMddHHmmss}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        AuditService.Log("Xuất biểu mẫu", "Mẫu NA17 A4", $"In phiếu khai báo NA17 cho {guests.Count} khách nước ngoài", _propertyId);
        StatusText.Text = $"Đã mở Phiếu khai báo tạm trú NA17 ({guests.Count} khách) sẵn sàng in.";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void ExportNa17Csv_Click(object? sender, RoutedEventArgs e)
    {
        var guests = GetEffectiveNa17Guests();
        if (guests.Count == 0)
        {
            StatusText.Text = "Chưa có dữ liệu khách nước ngoài để xuất CSV NA17.";
            return;
        }
        var sb = new StringBuilder();
        sb.AppendLine("STT,HO_VA_TEN,GIOI_TINH,NGAY_SINH,QUOC_TICH,LOAI_GIAY_TO,SO_HO_CHIEU,THI_THUC_TRC,NGAY_NHAP_CANH,CUA_KHAU,MUC_DICH,TAM_TRU_TU,TAM_TRU_DEN,PHONG");
        foreach (var g in guests)
        {
            sb.AppendLine($"{g.Index},{CsvCell(g.FullName)},{CsvCell(g.Gender)},{CsvCell(g.Dob)},{CsvCell(g.Nationality)},{CsvCell(g.DocType)},{CsvCell("'" + g.PassportNo)},{CsvCell(g.VisaInfo)},{CsvCell(g.EntryDate)},{CsvCell(g.EntryPort)},{CsvCell(g.Purpose)},{CsvCell(g.FromDate)},{CsvCell(g.ToDate)},{CsvCell(g.RoomName)}");
        }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"MauNA17_NuocNgoai_{DateTime.Now:yyyyMMdd}.csv");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        AuditService.Log("Xuất biểu mẫu", "Mẫu NA17 CSV", $"Xuất {Path.GetFileName(path)}", _propertyId);
        StatusText.Text = $"Đã xuất CSV NA17: {Path.GetFileName(path)} (Desktop)";
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private static string CsvCell(string? value)
    {
        var s = value ?? string.Empty;
        if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t' || s[0] == '\r'))
            s = "'" + s;
        return $"\"{s.Replace("\"", "\"\"")}\"";
    }
}

public class M08Row
{
    public int Index { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string DobStr { get; set; } = string.Empty;
    public string Gender { get; set; } = string.Empty;
    public string Nationality { get; set; } = "Việt Nam";
    public string IdCard { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string RoomName { get; set; } = string.Empty;
    public string CheckInStr { get; set; } = string.Empty;
    public string CheckOutStr { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
}

public class Na17GuestRow
{
    public int Index { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Gender { get; set; } = "Nam";
    public string Dob { get; set; } = string.Empty;
    public string Nationality { get; set; } = string.Empty;
    public string DocType { get; set; } = string.Empty;
    public string PassportNo { get; set; } = string.Empty;
    public string VisaInfo { get; set; } = string.Empty;
    public string EntryDate { get; set; } = string.Empty;
    public string EntryPort { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public string FromDate { get; set; } = string.Empty;
    public string ToDate { get; set; } = string.Empty;
    public string RoomName { get; set; } = string.Empty;
    public string EntrySummary => string.IsNullOrWhiteSpace(EntryDate) && string.IsNullOrWhiteSpace(EntryPort)
        ? "—"
        : $"{EntryDate} · {EntryPort}";
}

internal sealed record ExistingGuestPick(
    string FullName,
    string Gender,
    string Dob,
    string IdCard,
    string RoomName,
    string FromDate,
    string ToDate);


using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UniStayDesktop.Models;

namespace UniStayDesktop.Dialogs;

public partial class CheckoutSettlementDialog : Window
{
    private readonly Room _room;
    private readonly Property _property;
    private readonly string _tenantName;
    private readonly decimal _unpaidDebt;
    private bool _isReady;

    public bool ShouldCloseContracts => CloseContractsCheck.IsChecked == true;
    public decimal AvailableDepositForDebt
    {
        get
        {
            var (_, elecCost, deduction, _) = Compute();
            return Math.Max(0m, _room.Deposit - elecCost - deduction);
        }
    }

    public CheckoutSettlementDialog(Room room, Property property, string tenantName, decimal unpaidDebt, int lastMeterReading)
    {
        _room = room;
        _property = property;
        _tenantName = tenantName;
        _unpaidDebt = unpaidDebt;

        InitializeComponent();
        TitleText.Text = $"Quyết toán trả phòng · Phòng {room.Name}";
        SubText.Text = $"Khách thuê: {tenantName} · Giá điện: {property.ElectricUnitPrice:N0}đ/kWh";
        DepositText.Text = $"{room.Deposit:N0}đ";
        UnpaidDebtText.Text = $"{unpaidDebt:N0}đ";
        OldMeterBox.Text = lastMeterReading.ToString();
        FinalMeterBox.Text = lastMeterReading.ToString();
        _isReady = true;
        Recalc();
    }

    private void Recalc_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isReady) Recalc();
    }

    private async void CheckRoomAssets_Click(object? sender, RoutedEventArgs e)
    {
        var dlg = new RoomAssetsDialog(_room, _property, _tenantName);
        await dlg.ShowDialog(this);
        if (dlg.DamagedCompensationTotal > 0)
        {
            DeductionBox.Text = dlg.DamagedCompensationTotal.ToString("0");
            ReasonBox.Text = dlg.DamagedSummary;
            Recalc();
        }
    }

    private (int kwh, decimal elecCost, decimal deduction, decimal netRefund) Compute()
    {
        int oldM = int.TryParse(OldMeterBox.Text, out var o) ? o : 0;
        int newM = int.TryParse(FinalMeterBox.Text, out var n) ? n : oldM;
        int kwh = Math.Max(0, newM - oldM);
        decimal elecCost = kwh * _property.ElectricUnitPrice;
        decimal deduction = decimal.TryParse(DeductionBox.Text, out var d) && d >= 0 ? d : 0;
        decimal net = _room.Deposit - _unpaidDebt - elecCost - deduction;
        return (kwh, elecCost, deduction, net);
    }

    private void Recalc()
    {
        var (_, elecCost, _, net) = Compute();
        FinalElectricCostBox.Text = $"{elecCost:N0}đ";
        if (net >= 0)
        {
            ResultLabel.Text = "SỐ TIỀN HOÀN TRẢ KHÁCH:";
            ResultAmountText.Text = $"{net:N0}đ";
        }
        else
        {
            ResultLabel.Text = "KHÁCH CẦN ĐÓNG THÊM:";
            ResultAmountText.Text = $"{Math.Abs(net):N0}đ";
        }
    }

    private void PrintSettlementA4_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? string.Empty);

        var (kwh, elecCost, deduction, net) = Compute();
        var reason = string.IsNullOrWhiteSpace(ReasonBox.Text) ? "Không phát sinh hư hỏng" : ReasonBox.Text.Trim();
        var netLabel = net >= 0 ? $"Chủ nhà hoàn trả lại cho Bên B: <b>{net:N0} VNĐ</b>" : $"Bên B thanh toán bổ sung cho Chủ nhà: <b>{Math.Abs(net):N0} VNĐ</b>";

        var html = $@"<!DOCTYPE html><html lang=""vi""><head><meta charset=""utf-8""/><title>Biên bản Thanh lý Phòng {E(_room.Name)}</title>
<style>
  @page {{ size: A4; margin: 16mm 18mm; }}
  body {{ font-family: 'Times New Roman', serif; font-size: 13.5px; line-height: 1.55; color: #111; }}
  .center {{ text-align: center; }}
  table {{ width: 100%; border-collapse: collapse; margin: 12px 0; }}
  th, td {{ border: 1px solid #333; padding: 7px 10px; }}
  .right {{ text-align: right; }}
</style></head><body onload=""window.print()"">
  <div class=""center""><b>CỘNG HOÀ XÃ HỘI CHỦ NGHĨA VIỆT NAM</b><br/><u>Độc lập - Tự do - Hạnh phúc</u></div>
  <h2 class=""center"" style=""margin:12px 0 4px;"">BIÊN BẢN THANH LÝ HỢP ĐỒNG &amp; QUYẾT TOÁN TIỀN CỌC</h2>
  <div class=""center"">Cơ sở: <b>{E(_property.Name)}</b> · Phòng: <b>{E(_room.Name)}</b> · Ngày thanh lý: {DateTime.Now:dd/MM/yyyy}</div>
  <p>Hôm nay, đại diện <b>Bên A (Chủ nhà): {E(_property.BankAccountHolder)}</b> và <b>Bên B (Người thuê): {E(_tenantName)}</b> thống nhất kiểm tra bàn giao phòng, chìa khoá và quyết toán tài chính như sau:</p>
  <table>
    <tr><th>Khoản mục quyết toán</th><th class=""right"">Số tiền (VNĐ)</th></tr>
    <tr><td>(+) Tiền đặt cọc Bên A đang giữ</td><td class=""right""><b>+{_room.Deposit:N0}đ</b></td></tr>
    <tr><td>(-) Công nợ hoá đơn các kỳ trước chưa thanh toán</td><td class=""right"">-{_unpaidDebt:N0}đ</td></tr>
    <tr><td>(-) Tiền điện lẻ chốt trả phòng ({kwh} kWh × {_property.ElectricUnitPrice:N0}đ)</td><td class=""right"">-{elecCost:N0}đ</td></tr>
    <tr><td>(-) Khấu trừ hư hỏng / vệ sinh ({E(reason)})</td><td class=""right"">-{deduction:N0}đ</td></tr>
  </table>
  <p style=""font-size:15px;""><b>KẾT LUẬN QUYẾT TOÁN:</b> {netLabel}.</p>
  <p>Sau khi hai bên hoàn tất giao nhận tiền và chìa khoá, hợp đồng thuê Phòng {E(_room.Name)} chấm dứt hiệu lực và hai bên không còn khiếu nại về sau.</p>
  <div style=""margin-top:28px;display:flex;justify-content:space-between;text-align:center;"">
    <div style=""width:45%""><b>ĐẠI DIỆN BÊN A (CHỦ NHÀ)</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(_property.BankAccountHolder)}</b></div>
    <div style=""width:45%""><b>ĐẠI DIỆN BÊN B (NGƯỜI THUÊ)</b><br/><i>(Ký, ghi rõ họ tên)</i><br/><br/><br/><b>{E(_tenantName)}</b></div>
  </div>
</body></html>";

        var safeRoom = string.Concat(_room.Name.Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_'));
        var path = Path.Combine(Path.GetTempPath(), $"ThanhLy_P{safeRoom}_{DateTime.Now:yyyyMMddHHmm}.html");
        File.WriteAllText(path, html, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void Confirm_Click(object? sender, RoutedEventArgs e) => Close(true);
    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}

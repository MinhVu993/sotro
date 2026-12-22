using System;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using UniStayDesktop.Controls;
using UniStayDesktop.Models;
using ZXing;
using ZXing.Common;
using ZXing.Windows.Compatibility;

namespace UniStayDesktop.Dialogs;

public partial class InvoiceReceiptDialog : Window
{
    private readonly Invoice _invoice;
    private readonly Property _property;
    private string _qrBase64 = string.Empty;

    public InvoiceReceiptDialog(Invoice invoice, Property property)
    {
        _invoice = invoice;
        _property = property;
        InitializeComponent();
        BindData();
    }

    private void BindData()
    {
        PropNameText.Text = _property.Name.ToUpperInvariant();
        PropAddressText.Text = _property.Address;
        ReceiptMetaText.Text = $"Số: #HD-{_invoice.Id:D4} · Kỳ {_invoice.Period}";
        PrintDateText.Text = $"Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}";

        RoomText.Text = $"P.{_invoice.Room?.Name}";
        TenantText.Text = _invoice.TenantName;
        DueDateText.Text = _invoice.DueDate.ToString("dd/MM/yyyy");

        bool isShortStay = _invoice.Note.StartsWith("Lưu trú", StringComparison.OrdinalIgnoreCase);
        DueDateRow.IsVisible = !isShortStay;
        StayTimeRow.IsVisible = isShortStay;
        if (isShortStay)
        {
            StayTimeText.Text = _invoice.Note.Replace("Lưu trú ", "").Trim();
        }

        RentLabelText.Text = isShortStay ? "Tiền phòng lưu trú" : $"Tiền phòng ({_invoice.Period})";
        RentAmountText.Text = $"{_invoice.RoomRent:N0}đ";

        ElecRow.IsVisible = !isShortStay;
        WaterRow.IsVisible = !isShortStay;
        WifiRow.IsVisible = !isShortStay;
        TrashRow.IsVisible = !isShortStay;

        ElecLabelText.Text = $"Tiền điện ({_invoice.ElectricKwh} kWh)";
        ElecAmountText.Text = $"{_invoice.ElectricAmount:N0}đ";

        decimal waterAmt = _invoice.HasFeeSnapshot ? _invoice.WaterAmount : _property.WaterUnitPrice;
        decimal wifiAmt = _invoice.HasFeeSnapshot ? _invoice.WifiAmount : _property.WifiFee;
        decimal trashAmt = _invoice.HasFeeSnapshot ? _invoice.TrashAmount : _property.TrashFee;
        decimal parking = isShortStay
            ? _invoice.OtherFees
            : (_invoice.HasFeeSnapshot
                ? _invoice.ParkingAmount
                : Math.Max(0, _invoice.OtherFees - _property.WaterUnitPrice - _property.WifiFee - _property.TrashFee));
        WaterAmountText.Text = $"{waterAmt:N0}đ";
        WifiAmountText.Text = $"{wifiAmt:N0}đ";
        TrashAmountText.Text = $"{trashAmt:N0}đ";
        ParkingLabelText.Text = isShortStay ? "Đồ uống / Dịch vụ" : "Phí gửi xe / khác";
        ParkingAmountText.Text = $"{parking:N0}đ";
        ParkingRow.IsVisible = parking > 0;

        TotalAmountText.Text = $"{_invoice.TotalAmount:N0}đ";
        PaidAmountText.Text = $"{_invoice.PaidAmount:N0}đ";
        DebtAmountText.Text = $"{_invoice.RemainingAmount:N0}đ";
        StatusText.Text = _invoice.StatusLabel.ToUpperInvariant();

        BankInfoText.Text = $"{_property.BankName} · {_property.BankAccountNumber}";
        BankHolderText.Text = _property.BankAccountHolder;

        GenerateInvoiceQrCode(parking);
    }

    private void GenerateInvoiceQrCode(decimal parking)
    {
        try
        {
            decimal amountToPay = _invoice.RemainingAmount > 0 ? _invoice.RemainingAmount : _invoice.TotalAmount;
            string transferNote = $"P{_invoice.Room?.Name} T{_invoice.Period}";
            string payload = VietQrHelper.BuildVietQrPayload(_property.BankName, _property.BankAccountNumber, amountToPay, transferNote);
            QrCaptionText.Text = $"VietQR · {amountToPay:N0}đ · ND: {transferNote}";

            var writer = new BarcodeWriter
            {
                Format = BarcodeFormat.QR_CODE,
                Options = new EncodingOptions
                {
                    Width = 220,
                    Height = 220,
                    Margin = 1,
                    PureBarcode = true
                }
            };
            writer.Options.Hints[EncodeHintType.CHARACTER_SET] = "UTF-8";

            using var bmp = writer.Write(payload);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            var bytes = ms.ToArray();
            _qrBase64 = Convert.ToBase64String(bytes);

            using var avMs = new MemoryStream(bytes);
            ReceiptQrImage.Source = new Bitmap(avMs);
        }
        catch
        {
            // Ignore QR generation errors
        }
    }

    private void Print_Click(object? sender, RoutedEventArgs e)
    {
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? string.Empty);

        bool isShortStay = _invoice.Note.StartsWith("Lưu trú", StringComparison.OrdinalIgnoreCase);
        decimal parking = isShortStay ? 0 : Math.Max(0, _invoice.OtherFees - _property.WaterUnitPrice - _property.WifiFee - _property.TrashFee);
        string metaDateLine = isShortStay
            ? $@"<div class=""row""><span>Thời gian:</span><span>{E(_invoice.Note.Replace("Lưu trú ", "").Trim())}</span></div>"
            : $@"<div class=""row""><span>Hạn TT:</span><span>{_invoice.DueDate:dd/MM/yyyy}</span></div>";
        string lineItemsHtml = isShortStay
            ? $@"<div class=""row""><span>Tiền phòng lưu trú</span><span>{_invoice.RoomRent:N0}đ</span></div>
  {(_invoice.OtherFees > 0 ? $@"<div class=""row""><span>Đồ uống / Dịch vụ</span><span>{_invoice.OtherFees:N0}đ</span></div>" : "")}"
            : $@"<div class=""row""><span>Tiền phòng ({E(_invoice.Period)})</span><span>{_invoice.RoomRent:N0}đ</span></div>
  <div class=""row""><span>Tiền điện ({_invoice.ElectricKwh} kWh)</span><span>{_invoice.ElectricAmount:N0}đ</span></div>
  <div class=""row""><span>Tiền nước</span><span>{_property.WaterUnitPrice:N0}đ</span></div>
  <div class=""row""><span>Phí Internet / Wifi</span><span>{_property.WifiFee:N0}đ</span></div>
  <div class=""row""><span>Phí rác &amp; vệ sinh</span><span>{_property.TrashFee:N0}đ</span></div>
  {(parking > 0 ? $@"<div class=""row""><span>Phí gửi xe / khác</span><span>{parking:N0}đ</span></div>" : "")}";

        var html = $@"<!DOCTYPE html>
<html lang=""vi"">
<head>
<meta charset=""utf-8""/>
<title>Hoá đơn #HD-{_invoice.Id:D4}</title>
<style>
  @page {{ size: 80mm auto; margin: 0; }}
  body {{
    font-family: 'JetBrains Mono', 'Consolas', monospace;
    width: 72mm;
    margin: 0 auto;
    padding: 4mm 2mm;
    color: #000;
    font-size: 11px;
    line-height: 1.45;
  }}
  .center {{ text-align: center; }}
  .bold {{ font-weight: 700; }}
  .title {{ font-size: 14px; font-weight: 800; margin-bottom: 2px; }}
  .sub {{ font-size: 10px; color: #333; }}
  .hr {{ border-top: 1px dashed #000; margin: 7px 0; }}
  .row {{ display: flex; justify-content: space-between; margin: 3px 0; }}
  .total {{ font-size: 13px; font-weight: 800; }}
  .footer {{ margin-top: 10px; font-size: 10px; text-align: center; }}
</style>
</head>
<body onload=""window.print()"">
  <div class=""center title"">{E(_property.Name.ToUpperInvariant())}</div>
  <div class=""center sub"">{E(_property.Address)}</div>
  <div class=""hr""></div>
  <div class=""center bold"" style=""font-size:13px;"">PHIẾU THU TIỀN PHÒNG</div>
  <div class=""center sub"">Số: #HD-{_invoice.Id:D4} · Kỳ {E(_invoice.Period)}</div>
  <div class=""center sub"">Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}</div>
  <div class=""hr""></div>
  <div class=""row""><span>Phòng:</span><span class=""bold"">P.{E(_invoice.Room?.Name)}</span></div>
  <div class=""row""><span>Khách thuê:</span><span class=""bold"">{E(_invoice.TenantName)}</span></div>
  {metaDateLine}
  <div class=""hr""></div>
  <div class=""row bold""><span>NỘI DUNG</span><span>THÀNH TIỀN</span></div>
  {lineItemsHtml}
  <div class=""hr""></div>
  <div class=""row total""><span>TỔNG CỘNG:</span><span>{_invoice.TotalAmount:N0}đ</span></div>
  <div class=""row""><span>Đã thanh toán:</span><span>{_invoice.PaidAmount:N0}đ</span></div>
  <div class=""row bold""><span>Còn nợ:</span><span>{_invoice.RemainingAmount:N0}đ</span></div>
  <div class=""row""><span>Trạng thái:</span><span class=""bold"">{E(_invoice.StatusLabel.ToUpperInvariant())}</span></div>
  <div class=""hr""></div>
  <div class=""center bold"" style=""font-size:10px;"">THÔNG TIN CHUYỂN KHOẢN</div>
  <div class=""center"">{E(_property.BankName)} · {E(_property.BankAccountNumber)}</div>
  <div class=""center sub"">{E(_property.BankAccountHolder)}</div>
  {(string.IsNullOrEmpty(_qrBase64) ? "" : $@"<div class=""center"" style=""margin:8px 0 4px;""><img src=""data:image/png;base64,{_qrBase64}"" style=""width:136px;height:136px;""/></div><div class=""center sub"">Quét mã QR để xem chi tiết chi phí</div>")}
  <div class=""hr""></div>
  <div class=""footer"">
    <div class=""bold"">Cảm ơn quý khách đã thanh toán!</div>
    <div>Powered by Sổ Trọ</div>
  </div>
</body>
</html>";

        var tempFile = Path.Combine(Path.GetTempPath(), $"SoTro_PhieuThu_HD{_invoice.Id:D4}.html");
        File.WriteAllText(tempFile, html, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(tempFile) { UseShellExecute = true });
    }

    private void CopyImageZalo_Click(object? sender, RoutedEventArgs e)
    {
        using var cardBmp = ClipboardImageHelper.RenderInvoiceCardBitmap(_invoice, _property);
        bool ok = ClipboardImageHelper.CopyBitmapToClipboard(cardBmp);
        CopyStatusText.Text = ok
            ? "Đã copy ảnh Phiếu thu + VietQR! Mở Zalo khách nhấn Ctrl + V để gửi ngay."
            : "Không thể truy cập Clipboard của Windows.";
        CopyStatusText.IsVisible = true;
    }

    private async void SavePng_Click(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Lưu ảnh phiếu thu PNG",
            SuggestedFileName = $"PhieuThu_P{_invoice.Room?.Name}_HD{_invoice.Id:D4}.png",
            FileTypeChoices = new[] { new FilePickerFileType("Ảnh PNG") { Patterns = new[] { "*.png" } } }
        });
        if (file == null) return;
        var path = file.TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        using var cardBmp = ClipboardImageHelper.RenderInvoiceCardBitmap(_invoice, _property);
        cardBmp.Save(path, ImageFormat.Png);
        CopyStatusText.Text = $"Đã lưu ảnh phiếu thu: {file.Name}";
        CopyStatusText.IsVisible = true;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using UniStayDesktop.Models;
using ZXing;
using ZXing.Common;
using ZXing.Windows.Compatibility;

namespace UniStayDesktop.Controls;

public static class ClipboardImageHelper
{
    private const uint CF_DIB = 8;
    private const uint GMEM_MOVEABLE = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    /// <summary>
    /// Đưa ảnh Bitmap trực tiếp vào Windows Clipboard ở chuẩn CF_DIB để Ctrl+V dán thẳng vào Zalo, Messenger, Word.
    /// </summary>
    public static bool CopyBitmapToClipboard(Bitmap bitmap)
    {
        using var bmpMs = new MemoryStream();
        bitmap.Save(bmpMs, ImageFormat.Bmp);
        byte[] bmpBytes = bmpMs.ToArray();
        if (bmpBytes.Length <= 14) return false;

        // Bỏ 14-byte BITMAPFILEHEADER để lấy khối DIB chuẩn của Windows
        int dibLen = bmpBytes.Length - 14;
        IntPtr hGlobal = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)dibLen);
        if (hGlobal == IntPtr.Zero) return false;

        IntPtr ptr = GlobalLock(hGlobal);
        if (ptr == IntPtr.Zero) return false;
        try
        {
            Marshal.Copy(bmpBytes, 14, ptr, dibLen);
        }
        finally
        {
            GlobalUnlock(hGlobal);
        }

        if (!OpenClipboard(IntPtr.Zero)) return false;
        try
        {
            EmptyClipboard();
            return SetClipboardData(CF_DIB, hGlobal) != IntPtr.Zero;
        }
        finally
        {
            CloseClipboard();
        }
    }

    /// <summary>
    /// Vẽ trọn vẹn phiếu thu K80 kèm mã VietQR độ phân giải cao (640px ngang), không bao giờ bị cắt cuộn.
    /// </summary>
    public static Bitmap RenderInvoiceCardBitmap(Invoice inv, Property prop)
    {
        bool isShortStay = inv.Note.StartsWith("Lưu trú", StringComparison.OrdinalIgnoreCase);
        decimal parking = isShortStay
            ? 0
            : Math.Max(0, inv.OtherFees - prop.WaterUnitPrice - prop.WifiFee - prop.TrashFee);

        int width = 640;
        int height = isShortStay ? (inv.OtherFees > 0 ? 1020 : 980) : (parking > 0 ? 1160 : 1120);

        var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.FromArgb(243, 246, 244));

        // Card container
        var cardRect = new Rectangle(20, 20, width - 40, height - 40);
        using (var whiteBrush = new SolidBrush(Color.White))
        using (var borderPen = new Pen(Color.FromArgb(214, 223, 218), 2f))
        {
            g.FillRectangle(whiteBrush, cardRect);
            g.DrawRectangle(borderPen, cardRect);
        }

        // Top accent bar
        using (var emeraldBrush = new SolidBrush(Color.FromArgb(20, 83, 56)))
            g.FillRectangle(emeraldBrush, 20, 20, width - 40, 8);

        using var fTitle = new Font("Consolas", 17, FontStyle.Bold);
        using var fSub = new Font("Consolas", 10.5f, FontStyle.Regular);
        using var fSection = new Font("Consolas", 14, FontStyle.Bold);
        using var fRow = new Font("Consolas", 11.5f, FontStyle.Regular);
        using var fRowBold = new Font("Consolas", 11.5f, FontStyle.Bold);
        using var fTotal = new Font("Consolas", 15.5f, FontStyle.Bold);

        using var bDark = new SolidBrush(Color.FromArgb(17, 24, 39));
        using var bMuted = new SolidBrush(Color.FromArgb(95, 107, 100));
        using var bEmerald = new SolidBrush(Color.FromArgb(20, 83, 56));
        using var bOrange = new SolidBrush(Color.FromArgb(232, 93, 4));
        using var dashPen = new Pen(Color.FromArgb(210, 218, 213), 1.2f) { DashStyle = DashStyle.Dash };

        var centerFmt = new StringFormat { Alignment = StringAlignment.Center };
        var rightFmt = new StringFormat { Alignment = StringAlignment.Far };

        float left = 52;
        float right = width - 52;
        float y = 46;

        g.DrawString(prop.Name.ToUpperInvariant(), fTitle, bEmerald, new RectangleF(left, y, right - left, 30), centerFmt);
        y += 30;
        g.DrawString(prop.Address, fSub, bMuted, new RectangleF(left, y, right - left, 38), centerFmt);
        y += 42;

        g.DrawLine(dashPen, left, y, right, y);
        y += 14;

        g.DrawString("PHIẾU THU TIỀN PHÒNG", fSection, bDark, new RectangleF(left, y, right - left, 26), centerFmt);
        y += 26;
        g.DrawString($"Số: #HD-{inv.Id:D4} · Kỳ {inv.Period} · Ngày {DateTime.Now:dd/MM/yyyy HH:mm}", fSub, bMuted, new RectangleF(left, y, right - left, 22), centerFmt);
        y += 28;

        g.DrawLine(dashPen, left, y, right, y);
        y += 14;

        void DrawRow(string label, string val, Font lf, Font vf, Brush vb)
        {
            g.DrawString(label, lf, bDark, left, y);
            g.DrawString(val, vf, vb, new RectangleF(left, y, right - left, 26), rightFmt);
            y += 28;
        }

        DrawRow("Phòng:", $"P.{inv.Room?.Name}", fRow, fRowBold, bDark);
        DrawRow("Khách thuê:", inv.TenantName, fRow, fRowBold, bDark);
        if (isShortStay)
            DrawRow("Lưu trú:", inv.Note.Replace("Lưu trú ", "").Trim(), fRow, fSub, bMuted);
        else
            DrawRow("Hạn thanh toán:", inv.DueDate.ToString("dd/MM/yyyy"), fRow, fRow, bDark);

        y += 4;
        g.DrawLine(dashPen, left, y, right, y);
        y += 14;

        DrawRow("KHOẢN MỤC", "THÀNH TIỀN", fRowBold, fRowBold, bMuted);
        if (isShortStay)
        {
            DrawRow("Tiền phòng lưu trú", $"{inv.RoomRent:N0}đ", fRow, fRowBold, bDark);
            if (inv.OtherFees > 0)
                DrawRow("Đồ uống / Dịch vụ", $"{inv.OtherFees:N0}đ", fRow, fRowBold, bDark);
        }
        else
        {
            DrawRow($"Tiền phòng ({inv.Period})", $"{inv.RoomRent:N0}đ", fRow, fRow, bDark);
            DrawRow($"Tiền điện ({inv.ElectricKwh} kWh)", $"{inv.ElectricAmount:N0}đ", fRow, fRow, bDark);
            DrawRow("Tiền nước", $"{prop.WaterUnitPrice:N0}đ", fRow, fRow, bDark);
            DrawRow("Phí Internet / Wifi", $"{prop.WifiFee:N0}đ", fRow, fRow, bDark);
            DrawRow("Phí rác & vệ sinh", $"{prop.TrashFee:N0}đ", fRow, fRow, bDark);
            if (parking > 0)
                DrawRow("Phí gửi xe / khác", $"{parking:N0}đ", fRow, fRow, bDark);
        }

        y += 4;
        g.DrawLine(dashPen, left, y, right, y);
        y += 14;

        g.DrawString("TỔNG CỘNG:", fTotal, bDark, left, y);
        g.DrawString($"{inv.TotalAmount:N0}đ", fTotal, bEmerald, new RectangleF(left, y, right - left, 32), rightFmt);
        y += 34;

        DrawRow("Đã thanh toán:", $"{inv.PaidAmount:N0}đ", fRow, fRowBold, bEmerald);
        DrawRow("Còn cần thanh toán:", $"{inv.RemainingAmount:N0}đ", fRowBold, fRowBold, bOrange);

        y += 6;
        g.DrawLine(dashPen, left, y, right, y);
        y += 14;

        g.DrawString("QUÉT MÃ VIETQR ĐỂ CHUYỂN KHOẢN", fRowBold, bEmerald, new RectangleF(left, y, right - left, 24), centerFmt);
        y += 24;
        g.DrawString($"{prop.BankName} · {prop.BankAccountNumber} · {prop.BankAccountHolder}", fSub, bDark, new RectangleF(left, y, right - left, 22), centerFmt);
        y += 26;

        decimal amountToPay = inv.RemainingAmount > 0 ? inv.RemainingAmount : inv.TotalAmount;
        string transferNote = $"HD{inv.Id:D4} P{inv.Room?.Name}";
        try
        {
            string payload = VietQrHelper.BuildVietQrPayload(prop.BankName, prop.BankAccountNumber, amountToPay, transferNote);
            var writer = new BarcodeWriter
            {
                Format = BarcodeFormat.QR_CODE,
                Options = new EncodingOptions { Width = 220, Height = 220, Margin = 1, PureBarcode = true }
            };
            writer.Options.Hints[EncodeHintType.CHARACTER_SET] = "UTF-8";
            using var qrBmp = writer.Write(payload);
            int qrX = (width - 220) / 2;
            g.DrawImage(qrBmp, qrX, (int)y, 220, 220);
            y += 226;
        }
        catch
        {
            y += 40;
        }

        g.DrawString($"Số tiền QR: {amountToPay:N0}đ · Nội dung CK: {transferNote}", fSub, bEmerald, new RectangleF(left, y, right - left, 22), centerFmt);
        y += 26;
        g.DrawString("Cảm ơn quý khách · Quản lý bởi Sổ Trọ", fSub, bMuted, new RectangleF(left, y, right - left, 22), centerFmt);

        return bmp;
    }
}


using System;
using System.Collections.Generic;
using System.Text;

namespace UniStayDesktop.Controls;

/// <summary>
/// Pure offline EMVCo / NAPAS 247 VietQR payload builder (CRC-16/CCITT-FALSE).
/// Scannable directly by all Vietnamese banking apps (VCB, TCB, MB, ACB, BIDV, VietinBank, VPBank, TPBank, Agribank, Sacombank...).
/// </summary>
public static class VietQrHelper
{
    private static readonly Dictionary<string, string> BankBins = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vietcombank"] = "970436", ["vcb"] = "970436",
        ["techcombank"] = "970407", ["tcb"] = "970407",
        ["mbbank"] = "970422", ["mb"] = "970422",
        ["acb"] = "970416",
        ["bidv"] = "970418",
        ["vietinbank"] = "970415", ["ctg"] = "970415",
        ["vpbank"] = "970432",
        ["tpbank"] = "970423",
        ["agribank"] = "970405",
        ["sacombank"] = "970403",
        ["hdbank"] = "970437",
        ["vib"] = "970441",
        ["shb"] = "970443",
        ["ocb"] = "970448",
        ["msb"] = "970426"
    };

    public static string BuildVietQrPayload(string bankName, string accountNumber, decimal amount, string addInfo)
    {
        string bin = ResolveBin(bankName);
        string acc = accountNumber.Trim().Replace(" ", "");
        string cleanInfo = RemoveDiacritics(addInfo).Trim();
        if (cleanInfo.Length > 25) cleanInfo = cleanInfo[..25];

        // Sub-tag 01: Beneficiary (BIN + Account)
        string beneficiary = Tlv("00", bin) + Tlv("01", acc);
        // Tag 38: Merchant Account Information (NAPAS 247 to Account)
        string merchantInfo = Tlv("00", "A000000727") + Tlv("01", beneficiary) + Tlv("02", "QRIBFTTA");

        var sb = new StringBuilder();
        sb.Append(Tlv("00", "01"));                   // Payload Format Indicator
        sb.Append(Tlv("01", amount > 0 ? "12" : "11")); // 12 = Dynamic (with amount), 11 = Static
        sb.Append(Tlv("38", merchantInfo));           // VietQR NAPAS 247
        sb.Append(Tlv("53", "704"));                  // Currency: VND (704)
        if (amount > 0)
            sb.Append(Tlv("54", Math.Round(amount).ToString("0")));
        sb.Append(Tlv("58", "VN"));                   // Country Code
        if (!string.IsNullOrEmpty(cleanInfo))
            sb.Append(Tlv("62", Tlv("08", cleanInfo))); // Additional Data: Purpose of Transaction

        sb.Append("6304");                            // CRC Tag + Length
        sb.Append(ComputeCrc16Ccitt(sb.ToString()));
        return sb.ToString();
    }

    private static string ResolveBin(string bankName)
    {
        var key = (bankName ?? "").Trim().Replace(" ", "");
        foreach (var kv in BankBins)
        {
            if (key.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }
        return "970436"; // Default Vietcombank BIN
    }

    private static string Tlv(string tag, string value) => $"{tag}{value.Length:D2}{value}";

    private static string ComputeCrc16Ccitt(string input)
    {
        ushort crc = 0xFFFF;
        foreach (byte b in Encoding.ASCII.GetBytes(input))
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc.ToString("X4");
    }

    private static string RemoveDiacritics(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (char c in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
        }
        return sb.ToString();
    }
}

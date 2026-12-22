using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UniStayDesktop.Data;
using UniStayDesktop.Models;

namespace UniStayDesktop.Services;

public enum MeterOcrMode
{
    OfflineCpu = 0,
    CloudVision = 1,
    AutoCloudWithOfflineFallback = 2
}

public class MeterOcrConfig
{
    public MeterOcrMode Mode { get; set; } = MeterOcrMode.OfflineCpu;
    public string CloudProvider { get; set; } = "Gemini"; // "Gemini" | "OpenAICompatible"
    public string ApiKey { get; set; } = string.Empty;
    public string ModelName { get; set; } = "gemini-2.5-flash";
    public string CustomEndpoint { get; set; } = "https://api.openai.com/v1/chat/completions";
}

public sealed class MeterScanResult
{
    public bool Success { get; init; }
    public int? SuggestedReading { get; init; }
    public int? MatchedRoomId { get; init; }
    public string? DetectedRoomCode { get; init; }
    public string EngineUsed { get; init; } = "Thủ công";
    public string Confidence { get; init; } = "Thủ công";
    public string RawText { get; init; } = string.Empty;
    public string Note { get; init; } = string.Empty;
    public bool IsWarning { get; init; }
}

public sealed class OcrParseOutput
{
    public int? Reading { get; init; }
    public string Confidence { get; init; } = "Thủ công";
    public string Note { get; init; } = string.Empty;
}

public static class MeterOcrParser
{
    private static readonly Regex DateRegex = new(@"\b\d{1,2}[/-]\d{1,2}[/-]\d{2,4}\b", RegexOptions.Compiled);
    private static readonly Regex ElectricalUnitNoiseRegex = new(@"\b\d+(?:\.\d+)?\s*(?:v|vac|hz|a|amp|rev/kwh|imp/kwh)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ParenthesizedRatingRegex = new(@"\b\d{1,2}\(\d{1,3}\)\s*A?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SerialLineRegex = new(@"(?:no\.?|s/n|sn|id|seri(?:al)?|ms|ma\s*so)[:\s#-]*\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DecimalReadingRegex = new(@"(?<![\d/.-])(\d{3,6})[.,](\d{1,2})(?![\d/.-])", RegexOptions.Compiled);
    private static readonly Regex SplitDecimalReadingRegex = new(@"(?<![\d/.-])(\d{4,5})\s+(\d)(?![\d])", RegexOptions.Compiled);
    private static readonly Regex DigitRunRegex = new(@"(?<![\d/.-])(\d{2,10})(?![\d/.-])", RegexOptions.Compiled);

    public static Room? MatchRoom(
        string? imagePath,
        string? ocrText,
        IReadOnlyList<Room> rooms,
        out string? detectedRoomCode)
    {
        detectedRoomCode = null;
        if (rooms.Count == 0) return null;

        // Sắp xếp phòng theo độ dài tên giảm dần để tránh khớp nhầm P10 với P101
        var orderedRooms = rooms
            .Where(r => !string.IsNullOrWhiteSpace(r.Name))
            .OrderByDescending(r => r.Name.Trim().Length)
            .ToList();

        // 1. Ưu tiên khớp từ nội dung OCR trên ảnh (nhãn dán P.101, A01, Phòng 102...)
        if (!string.IsNullOrWhiteSpace(ocrText))
        {
            string normalizedOcr = RemoveDiacritics(ocrText).ToUpperInvariant();
            foreach (var room in orderedRooms)
            {
                string code = RemoveDiacritics(room.Name.Trim()).ToUpperInvariant();
                if (IsRoomCodeInText(normalizedOcr, code))
                {
                    detectedRoomCode = room.Name;
                    return room;
                }
            }
        }

        // 2. Tiếp theo kiểm tra tên file ảnh (VD: P101.jpg, phong_102_thang12.png)
        if (!string.IsNullOrWhiteSpace(imagePath))
        {
            string fileName = RemoveDiacritics(Path.GetFileNameWithoutExtension(imagePath)).ToUpperInvariant();
            foreach (var room in orderedRooms)
            {
                string code = RemoveDiacritics(room.Name.Trim()).ToUpperInvariant();
                if (IsRoomCodeInText(fileName, code))
                {
                    detectedRoomCode = room.Name;
                    return room;
                }
            }
        }

        return null;
    }

    private static bool IsRoomCodeInText(string normalizedText, string normalizedRoomCode)
    {
        if (string.IsNullOrWhiteSpace(normalizedRoomCode)) return false;

        string escaped = Regex.Escape(normalizedRoomCode);
        // Khớp dạng có tiền tố P / P. / PHONG hoặc đứng độc lập
        string prefixedPattern = $@"(?:^|[^A-Z0-9])(?:P\.?\s*|PHONG\s*|ROOM\s*)?{escaped}(?:[^A-Z0-9]|$)";
        if (Regex.IsMatch(normalizedText, prefixedPattern, RegexOptions.IgnoreCase))
            return true;

        // Nếu tên phòng chỉ là số (VD "101"), cho phép "P101" viết liền
        if (normalizedRoomCode.All(char.IsDigit))
        {
            string tightPPattern = $@"(?:^|[^A-Z0-9])P{escaped}(?:[^A-Z0-9]|$)";
            if (Regex.IsMatch(normalizedText, tightPPattern, RegexOptions.IgnoreCase))
                return true;
        }

        return false;
    }

    public static OcrParseOutput ParseReadingCandidate(
        string? rawOcrText,
        int previousReading,
        string meterType,
        string? matchedRoomName = null)
    {
        if (string.IsNullOrWhiteSpace(rawOcrText))
        {
            return new OcrParseOutput
            {
                Reading = null,
                Confidence = "Thủ công",
                Note = "Không nhận diện được chữ số từ ảnh"
            };
        }

        string cleaned = rawOcrText.Replace('\r', '\n');
        cleaned = DateRegex.Replace(cleaned, " ");
        cleaned = ElectricalUnitNoiseRegex.Replace(cleaned, " ");
        cleaned = ParenthesizedRatingRegex.Replace(cleaned, " ");
        cleaned = SerialLineRegex.Replace(cleaned, " ");

        if (!string.IsNullOrWhiteSpace(matchedRoomName))
        {
            string normRoom = RemoveDiacritics(matchedRoomName.Trim());
            string roomEsc = Regex.Escape(normRoom);
            cleaned = Regex.Replace(cleaned, $@"(?:^|[^A-Z0-9])(?:P\.?\s*|PHONG\s*|ROOM\s*)?{roomEsc}(?:[^A-Z0-9]|$)", " ", RegexOptions.IgnoreCase);
        }

        string normalizedDigits = NormalizeDigitConfusions(cleaned);

        var candidates = new List<(int Value, int Score, string Reason)>();

        // 1. Dạng có dấu thập phân (VD: 05596.3 hoặc 1234,5 -> lấy phần nguyên 5596 / 1234)
        foreach (Match m in DecimalReadingRegex.Matches(normalizedDigits))
        {
            if (int.TryParse(m.Groups[1].Value, out int val) && val <= 999999)
            {
                int score = ScoreCandidate(val, previousReading, meterType, isDecimalMatch: true);
                candidates.Add((val, score, $"Bỏ phần lẻ .{m.Groups[2].Value}"));
            }
        }

        // 2. Dạng 5 số đen + khoảng trắng + 1 số đỏ cuối (VD: "05596 3" -> 5596)
        foreach (Match m in SplitDecimalReadingRegex.Matches(normalizedDigits))
        {
            if (int.TryParse(m.Groups[1].Value, out int val) && val <= 99999)
            {
                int score = ScoreCandidate(val, previousReading, meterType, isDecimalMatch: true);
                candidates.Add((val, score, $"Bỏ ô số đỏ cuối ({m.Groups[2].Value})"));
            }
        }

        // 3. Các chuỗi số nguyên liên tiếp
        foreach (Match m in DigitRunRegex.Matches(normalizedDigits))
        {
            string rawDigits = m.Groups[1].Value;
            if (!int.TryParse(rawDigits, out int val)) continue;

            // Bỏ SĐT VN (10 số bắt đầu 0) hoặc số serial quá dài (>7 chữ số)
            if (rawDigits.Length >= 8) continue;
            if (rawDigits.Length == 7 && val > 200000) continue;

            // Tránh năm 2020..2035 nếu không có thêm bối cảnh đồng hồ
            if (rawDigits.Length == 4 && val >= 2020 && val <= 2035 && previousReading > 0 && Math.Abs(val - previousReading) > 500)
                continue;

            int score = ScoreCandidate(val, previousReading, meterType, isDecimalMatch: false, digitLen: rawDigits.Length);
            candidates.Add((val, score, rawDigits.Length >= 5 ? "Đọc dãy số chính" : "Nhận diện chuỗi số"));

            // Xử lý thông minh công-tơ cơ 6 số dính liền số đỏ hàng phần mười (VD: ảnh đọc 055963 trong khi kỳ trước ~5400)
            if (rawDigits.Length == 6 && val > 9999 && val / 10 is int truncatedVal)
            {
                bool prevMakesTruncateBetter = previousReading > 0
                    && truncatedVal >= previousReading
                    && (val - previousReading) > (truncatedVal - previousReading) * 5
                    && (truncatedVal - previousReading) <= (meterType == "Water" ? 200 : 1500);

                if (prevMakesTruncateBetter || (previousReading == 0 && rawDigits.StartsWith("0")))
                {
                    int truncScore = ScoreCandidate(truncatedVal, previousReading, meterType, isDecimalMatch: true) + (prevMakesTruncateBetter ? 15 : 0);
                    candidates.Add((truncatedVal, truncScore, $"Tự bỏ số lẻ cuối ({rawDigits[^1]})"));
                }
            }
        }

        if (candidates.Count == 0)
        {
            return new OcrParseOutput
            {
                Reading = null,
                Confidence = "Thủ công",
                Note = "OCR chỉ thấy chữ/nhãn, chưa đọc được dãy số công-tơ"
            };
        }

        var best = candidates
            .OrderByDescending(c => c.Score)
            .ThenByDescending(c => c.Value >= previousReading)
            .First();

        string conf = best.Score >= 85 ? "Cao" : (best.Score >= 55 ? "Trung bình" : "Thấp");
        return new OcrParseOutput
        {
            Reading = best.Value,
            Confidence = conf,
            Note = best.Reason
        };
    }

    private static int ScoreCandidate(int val, int previousReading, string meterType, bool isDecimalMatch, int digitLen = 5)
    {
        int score = isDecimalMatch ? 72 : 55;
        if (digitLen >= 4 && digitLen <= 6) score += 10;

        int reasonableMaxDelta = meterType == "Water" ? 120 : 1200;

        if (previousReading > 0)
        {
            int delta = val - previousReading;
            if (delta >= 0 && delta <= reasonableMaxDelta)
                score += 35;
            else if (delta > reasonableMaxDelta && delta <= reasonableMaxDelta * 4)
                score += 12;
            else if (delta < 0)
                score -= 25;
            else
                score -= 15;
        }
        else if (val > 0 && val <= 99999)
        {
            score += 10;
        }

        return score;
    }

    public static string NormalizeDigitConfusions(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;

        // Chỉ chuẩn hóa các ký tự nằm cạnh chữ số (tránh biến chữ tiếng Việt thông thường thành số)
        var chars = input.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            bool prevIsDigit = i > 0 && char.IsDigit(chars[i - 1]);
            bool nextIsDigit = i + 1 < chars.Length && char.IsDigit(chars[i + 1]);
            if (!prevIsDigit && !nextIsDigit) continue;

            chars[i] = chars[i] switch
            {
                'O' or 'o' or 'Q' => '0',
                'I' or 'l' or '|' => '1',
                'Z' => '2',
                'S' => '5',
                'B' => '8',
                _ => chars[i]
            };
        }
        return new string(chars);
    }

    internal static string RemoveDiacritics(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string formD = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (char ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch == 'đ' ? 'd' : (ch == 'Đ' ? 'D' : ch));
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}

public static class MeterOcrService
{
    private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static string? ConfigPathOverride { get; set; }

    public static string ConfigPath => !string.IsNullOrWhiteSpace(ConfigPathOverride)
        ? ConfigPathOverride!
        : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SoTro",
            "meter-ocr-config.json");

    public static string MeterPhotosDirectory
    {
        get
        {
            string baseDir = Path.GetDirectoryName(AppDbContext.DbPath) ?? AppDbContext.DefaultDataDirectory;
            string photosDir = Path.Combine(baseDir, "MeterPhotos");
            Directory.CreateDirectory(photosDir);
            return photosDir;
        }
    }

    public static MeterOcrConfig LoadConfig()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<MeterOcrConfig>(json);
                if (cfg != null) return cfg;
            }
        }
        catch { }
        return new MeterOcrConfig();
    }

    public static void SaveConfig(MeterOcrConfig cfg)
    {
        var dir = Path.GetDirectoryName(ConfigPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ConfigPath, json);
    }

    public static string GetModeSummary(MeterOcrConfig? cfg = null)
    {
        cfg ??= LoadConfig();
        return cfg.Mode switch
        {
            MeterOcrMode.CloudVision when !string.IsNullOrWhiteSpace(cfg.ApiKey)
                => $"Cloud AI ({cfg.CloudProvider}: {cfg.ModelName}) · Không cần GPU",
            MeterOcrMode.AutoCloudWithOfflineFallback when !string.IsNullOrWhiteSpace(cfg.ApiKey)
                => $"Cloud AI + Offline CPU OCR · Không cần GPU",
            _ => "Offline CPU OCR (Windows) · Không cần mạng & GPU"
        };
    }

    public static string CopyPhotoToEvidenceStorage(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            return sourcePath;

        try
        {
            string photosDir = Path.GetFullPath(MeterPhotosDirectory);
            string fullSrc = Path.GetFullPath(sourcePath);
            if (fullSrc.StartsWith(photosDir, StringComparison.OrdinalIgnoreCase))
                return sourcePath;

            string ext = Path.GetExtension(sourcePath);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".jpg";
            string destPath = Path.Combine(photosDir, $"meter_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}"[..36] + ext);
            File.Copy(sourcePath, destPath, true);
            return destPath;
        }
        catch
        {
            return sourcePath;
        }
    }

    public static async Task<IReadOnlyList<MeterScanResult>> ScanBatchAsync(
        IReadOnlyList<string> imagePaths,
        IReadOnlyList<Room> rooms,
        IReadOnlyDictionary<int, int> latestReadingsByRoom,
        string meterType,
        CancellationToken ct = default)
    {
        if (imagePaths.Count == 0)
            return Array.Empty<MeterScanResult>();

        var cfg = LoadConfig();
        bool canUseCloud = (cfg.Mode == MeterOcrMode.CloudVision || cfg.Mode == MeterOcrMode.AutoCloudWithOfflineFallback)
            && !string.IsNullOrWhiteSpace(cfg.ApiKey);

        var results = new MeterScanResult[imagePaths.Count];
        var offlineIndices = new List<int>();

        if (canUseCloud)
        {
            for (int i = 0; i < imagePaths.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var cloudRes = await TryAnalyzeSingleWithCloudAsync(
                    imagePaths[i], rooms, latestReadingsByRoom, meterType, cfg, ct);
                if (cloudRes != null)
                {
                    results[i] = cloudRes;
                }
                else if (cfg.Mode == MeterOcrMode.AutoCloudWithOfflineFallback)
                {
                    offlineIndices.Add(i);
                }
                else
                {
                    results[i] = new MeterScanResult
                    {
                        Success = false,
                        EngineUsed = $"Cloud AI ({cfg.CloudProvider})",
                        Confidence = "Thủ công",
                        Note = "Không kết nối được Cloud Vision API — vui lòng nhập tay",
                        IsWarning = true
                    };
                }
            }
        }
        else
        {
            for (int i = 0; i < imagePaths.Count; i++)
                offlineIndices.Add(i);
        }

        if (offlineIndices.Count > 0)
        {
            var offlinePaths = offlineIndices.Select(idx => imagePaths[idx]).ToList();
            var offlineResults = await ScanBatchOfflineWindowsOcrAsync(
                offlinePaths, rooms, latestReadingsByRoom, meterType, ct);

            for (int j = 0; j < offlineIndices.Count; j++)
            {
                results[offlineIndices[j]] = offlineResults[j];
            }
        }

        return results;
    }

    public static async Task<MeterScanResult> ScanSingleAsync(
        string imagePath,
        IReadOnlyList<Room> rooms,
        IReadOnlyDictionary<int, int> latestReadingsByRoom,
        string meterType,
        int? overrideRoomId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
        {
            return new MeterScanResult
            {
                Success = false,
                EngineUsed = "Thủ công",
                Confidence = "Thủ công",
                Note = "Không tìm thấy tệp ảnh",
                IsWarning = true
            };
        }

        if (overrideRoomId.HasValue)
        {
            var targetRoom = rooms.Where(r => r.Id == overrideRoomId.Value).ToList();
            var singleRes = await ScanBatchAsync(new[] { imagePath }, targetRoom, latestReadingsByRoom, meterType, ct);
            return singleRes[0];
        }

        var res = await ScanBatchAsync(new[] { imagePath }, rooms, latestReadingsByRoom, meterType, ct);
        return res[0];
    }

    public static async Task<(bool Ok, string Message)> TestOcrSetupAsync(CancellationToken ct = default)
    {
        string tempPng = Path.Combine(Path.GetTempPath(), $"sotro_ocr_test_{Guid.NewGuid():N}.png");
        try
        {
            using (var bmp = new Bitmap(420, 160))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                using var fontTag = new Font("Arial", 18, FontStyle.Bold);
                using var fontDigits = new Font("Consolas", 30, FontStyle.Bold);
                g.DrawString("P.101", fontTag, Brushes.Black, 150, 12);
                g.FillRectangle(Brushes.Black, 40, 56, 340, 74);
                g.DrawString("04521 8", fontDigits, Brushes.White, 68, 70);
                bmp.Save(tempPng, ImageFormat.Png);
            }

            var dummyRooms = new List<Room> { new() { Id = 1, Name = "101" } };
            var latest = new Dictionary<int, int> { { 1, 4410 } };
            var res = await ScanSingleAsync(tempPng, dummyRooms, latest, "Electric", null, ct);

            if (res.SuggestedReading == 4521)
            {
                return (true, $"Kiểm tra thành công ({res.EngineUsed})! Đọc được P.{res.DetectedRoomCode ?? "101"} → {res.SuggestedReading} kWh.");
            }
            return (res.Success, $"{res.EngineUsed}: đọc được '{res.RawText}' → gợi ý {res.SuggestedReading?.ToString() ?? "không có"} ({res.Note})");
        }
        catch (Exception ex)
        {
            return (false, $"Lỗi kiểm tra OCR: {ex.Message}");
        }
        finally
        {
            try { if (File.Exists(tempPng)) File.Delete(tempPng); } catch { }
        }
    }

    private static async Task<IReadOnlyList<MeterScanResult>> ScanBatchOfflineWindowsOcrAsync(
        IReadOnlyList<string> imagePaths,
        IReadOnlyList<Room> rooms,
        IReadOnlyDictionary<int, int> latestReadingsByRoom,
        string meterType,
        CancellationToken ct)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sotro_ocr_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // Tạo các biến thể ảnh đã sửa hướng EXIF & tăng tương phản để OCR chính xác hơn
            var variantJobs = new List<(int OriginalIndex, string VariantPath, string Kind)>();
            for (int i = 0; i < imagePaths.Count; i++)
            {
                string src = imagePaths[i];
                if (string.IsNullOrWhiteSpace(src) || !File.Exists(src))
                    continue;

                var created = CreatePreprocessedVariants(src, tempDir, i);
                foreach (var item in created)
                    variantJobs.Add((i, item.Path, item.Kind));
            }

            if (variantJobs.Count == 0)
            {
                return imagePaths.Select(_ => new MeterScanResult
                {
                    Success = false,
                    EngineUsed = "Windows OCR (CPU)",
                    Confidence = "Thủ công",
                    Note = "Không đọc được tệp ảnh",
                    IsWarning = true
                }).ToList();
            }

            var ocrOutputs = await ExecuteWindowsOcrPowerShellAsync(
                variantJobs.Select(v => v.VariantPath).ToList(), ct);

            var results = new MeterScanResult[imagePaths.Count];
            for (int i = 0; i < imagePaths.Count; i++)
            {
                var texts = new List<string>();
                string? lastErr = null;
                for (int k = 0; k < variantJobs.Count; k++)
                {
                    if (variantJobs[k].OriginalIndex != i) continue;
                    if (ocrOutputs.TryGetValue(variantJobs[k].VariantPath, out var o))
                    {
                        if (!string.IsNullOrWhiteSpace(o.Text))
                            texts.Add(o.Text);
                        if (!string.IsNullOrWhiteSpace(o.Error))
                            lastErr = o.Error;
                    }
                }

                string combinedText = string.Join("\n", texts);
                var matchedRoom = MeterOcrParser.MatchRoom(imagePaths[i], combinedText, rooms, out string? detectedRoomCode);
                int prevReading = matchedRoom != null && latestReadingsByRoom.TryGetValue(matchedRoom.Id, out int p) ? p : 0;

                // Thử parse trên từng biến thể để chọn kết quả tự tin nhất
                OcrParseOutput bestParse = new();
                foreach (var t in texts)
                {
                    var parsed = MeterOcrParser.ParseReadingCandidate(t, prevReading, meterType, matchedRoom?.Name);
                    if (parsed.Reading.HasValue && (!bestParse.Reading.HasValue || ConfidenceRank(parsed.Confidence) > ConfidenceRank(bestParse.Confidence)))
                    {
                        bestParse = parsed;
                    }
                }
                if (!bestParse.Reading.HasValue)
                    bestParse = MeterOcrParser.ParseReadingCandidate(combinedText, prevReading, meterType, matchedRoom?.Name);

                if (!string.IsNullOrWhiteSpace(lastErr) && texts.Count == 0)
                {
                    results[i] = new MeterScanResult
                    {
                        Success = false,
                        MatchedRoomId = matchedRoom?.Id,
                        DetectedRoomCode = detectedRoomCode,
                        EngineUsed = "Windows OCR (CPU)",
                        Confidence = "Thủ công",
                        RawText = combinedText,
                        Note = lastErr,
                        IsWarning = true
                    };
                }
                else
                {
                    string statusNote = bestParse.Reading.HasValue
                        ? $"OCR ({bestParse.Confidence}): {bestParse.Reading} — {bestParse.Note}"
                        : $"{bestParse.Note} (vui lòng nhập tay)";

                    results[i] = new MeterScanResult
                    {
                        Success = bestParse.Reading.HasValue,
                        SuggestedReading = bestParse.Reading,
                        MatchedRoomId = matchedRoom?.Id,
                        DetectedRoomCode = detectedRoomCode,
                        EngineUsed = "Windows OCR (CPU)",
                        Confidence = bestParse.Confidence,
                        RawText = combinedText,
                        Note = statusNote,
                        IsWarning = !bestParse.Reading.HasValue
                    };
                }
            }

            return results;
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static int ConfidenceRank(string conf) => conf switch
    {
        "Cao" => 3,
        "Trung bình" => 2,
        "Thấp" => 1,
        _ => 0
    };

    private static List<(string Path, string Kind)> CreatePreprocessedVariants(string srcPath, string tempDir, int idx)
    {
        var list = new List<(string, string)>();
        try
        {
            using var raw = Image.FromFile(srcPath);
            ApplyExifOrientation(raw);

            int maxDim = Math.Max(raw.Width, raw.Height);
            double scale = 1.0;
            if (maxDim < 900 && maxDim > 0)
                scale = 1000.0 / maxDim;
            else if (maxDim > 1600)
                scale = 1600.0 / maxDim;

            int w = Math.Max(1, (int)Math.Round(raw.Width * scale));
            int h = Math.Max(1, (int)Math.Round(raw.Height * scale));

            using var normalized = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(normalized))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(raw, 0, 0, w, h);
            }

            string p1 = Path.Combine(tempDir, $"v{idx}_norm.png");
            normalized.Save(p1, ImageFormat.Png);
            list.Add((p1, "norm"));

            // Biến thể tăng tương phản để tách chữ số trên mặt đồng hồ tối/bóng
            using var contrast = CreateHighContrastGrayscale(normalized);
            string p2 = Path.Combine(tempDir, $"v{idx}_hc.png");
            contrast.Save(p2, ImageFormat.Png);
            list.Add((p2, "hc"));
        }
        catch
        {
            list.Add((srcPath, "raw"));
        }
        return list;
    }

    private static void ApplyExifOrientation(Image img)
    {
        const int ExifOrientationTag = 0x0112;
        if (!img.PropertyIdList.Contains(ExifOrientationTag)) return;
        try
        {
            var prop = img.GetPropertyItem(ExifOrientationTag);
            if (prop?.Value == null || prop.Value.Length < 2) return;
            ushort orientation = BitConverter.ToUInt16(prop.Value, 0);
            var flip = orientation switch
            {
                2 => RotateFlipType.RotateNoneFlipX,
                3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone,
                7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone
            };
            if (flip != RotateFlipType.RotateNoneFlipNone)
                img.RotateFlip(flip);
        }
        catch { }
    }

    private static Bitmap CreateHighContrastGrayscale(Bitmap src)
    {
        int w = src.Width;
        int h = src.Height;
        var dst = new Bitmap(w, h, PixelFormat.Format24bppRgb);

        var rect = new Rectangle(0, 0, w, h);
        var srcData = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var dstData = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);

        try
        {
            int totalBytes = Math.Abs(srcData.Stride) * h;
            byte[] srcBuf = new byte[totalBytes];
            byte[] dstBuf = new byte[totalBytes];
            System.Runtime.InteropServices.Marshal.Copy(srcData.Scan0, srcBuf, 0, totalBytes);

            int stride = Math.Abs(srcData.Stride);
            for (int y = 0; y < h; y++)
            {
                int rowOffset = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int off = rowOffset + x * 3;
                    int b = srcBuf[off];
                    int g = srcBuf[off + 1];
                    int r = srcBuf[off + 2];
                    int luma = (r * 77 + g * 150 + b * 29) >> 8;

                    // Kéo giãn tương phản xung quanh ngưỡng trung bình để làm sắc nét số cơ/LCD
                    int stretched = (int)((luma - 128) * 1.65 + 128);
                    byte v = (byte)Math.Clamp(stretched, 0, 255);
                    dstBuf[off] = v;
                    dstBuf[off + 1] = v;
                    dstBuf[off + 2] = v;
                }
            }

            System.Runtime.InteropServices.Marshal.Copy(dstBuf, 0, dstData.Scan0, totalBytes);
        }
        finally
        {
            src.UnlockBits(srcData);
            dst.UnlockBits(dstData);
        }

        return dst;
    }

    private sealed class PsOcrRecord
    {
        [JsonPropertyName("path")] public string Path { get; set; } = string.Empty;
        [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
        [JsonPropertyName("error")] public string Error { get; set; } = string.Empty;
    }

    private static async Task<Dictionary<string, (string Text, string Error)>> ExecuteWindowsOcrPowerShellAsync(
        IReadOnlyList<string> paths,
        CancellationToken ct)
    {
        var map = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        string workDir = Path.GetDirectoryName(paths[0]) ?? Path.GetTempPath();
        string inputJsonPath = Path.Combine(workDir, "ocr_inputs.json");
        string scriptPath = Path.Combine(workDir, "run_ocr.ps1");

        File.WriteAllText(inputJsonPath, JsonSerializer.Serialize(paths), new UTF8Encoding(false));

        const string psScript = @"
param([string]$InputJson)
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'
})[0]
function AwaitWinRt($op, $type) {
    $m = $asTaskGeneric.MakeGenericMethod($type)
    $t = $m.Invoke($null, @($op))
    return $t.GetAwaiter().GetResult()
}

$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics.Imaging, ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine, Windows.Media.Ocr, ContentType=WindowsRuntime]
$null = [Windows.Media.Ocr.OcrResult, Windows.Media.Ocr, ContentType=WindowsRuntime]
$null = [Windows.Globalization.Language, Windows.Globalization, ContentType=WindowsRuntime]

$engine = $null
try {
    $lang = New-Object Windows.Globalization.Language('en-US')
    if ([Windows.Media.Ocr.OcrEngine]::IsLanguageSupported($lang)) {
        $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($lang)
    }
} catch {}
if ($null -eq $engine) {
    $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
}

$files = Get-Content -Path $InputJson -Raw -Encoding UTF8 | ConvertFrom-Json
$out = @()
foreach ($p in $files) {
    $txt = ''
    $err = ''
    try {
        if ($null -eq $engine) {
            $err = 'Windows chưa có gói ngôn ngữ OCR (en-US). Hãy nhập tay hoặc bật Cloud Vision AI.'
        } else {
            $sf = AwaitWinRt ([Windows.Storage.StorageFile]::GetFileFromPathAsync($p)) ([Windows.Storage.StorageFile])
            $stream = AwaitWinRt ($sf.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
            try {
                $dec = AwaitWinRt ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
                $sb = AwaitWinRt ($dec.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
                $res = AwaitWinRt ($engine.RecognizeAsync($sb)) ([Windows.Media.Ocr.OcrResult])
                $txt = $res.Text
            } finally {
                if ($null -ne $stream) { $stream.Dispose() }
            }
        }
    } catch {
        $err = $_.Exception.Message
    }
    $out += [PSCustomObject]@{ path = [string]$p; text = [string]$txt; error = [string]$err }
}
ConvertTo-Json -InputObject $out -Compress
";
        File.WriteAllText(scriptPath, psScript, new UTF8Encoding(true));

        string psExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(psExe)) psExe = "powershell.exe";

        var psi = new ProcessStartInfo
        {
            FileName = psExe,
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\" -InputJson \"{inputJsonPath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi);
        if (proc == null) return map;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(35));

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = proc.StandardError.ReadToEndAsync(timeoutCts.Token);
        await proc.WaitForExitAsync(timeoutCts.Token);

        string stdout = (await stdoutTask).Trim();
        _ = await stderrTask;

        if (!string.IsNullOrWhiteSpace(stdout))
        {
            try
            {
                if (stdout.StartsWith("["))
                {
                    var items = JsonSerializer.Deserialize<List<PsOcrRecord>>(stdout);
                    if (items != null)
                    {
                        foreach (var item in items)
                            map[item.Path] = (item.Text, item.Error);
                    }
                }
                else if (stdout.StartsWith("{"))
                {
                    var single = JsonSerializer.Deserialize<PsOcrRecord>(stdout);
                    if (single != null)
                        map[single.Path] = (single.Text, single.Error);
                }
            }
            catch { }
        }

        return map;
    }

    private static async Task<MeterScanResult?> TryAnalyzeSingleWithCloudAsync(
        string imagePath,
        IReadOnlyList<Room> rooms,
        IReadOnlyDictionary<int, int> latestReadingsByRoom,
        string meterType,
        MeterOcrConfig cfg,
        CancellationToken ct)
    {
        try
        {
            byte[] jpegBytes = EncodeResizedJpeg(imagePath, 1280);
            string base64 = Convert.ToBase64String(jpegBytes);
            string meterDesc = meterType == "Water"
                ? "đồng hồ nước (chỉ lấy phần số đen m³, BỎ qua các số đỏ thập phân/lít)"
                : "công-tơ điện (chỉ lấy phần nguyên kWh, nếu có ô số đỏ cuối cùng bên phải thì BỎ ô đỏ)";

            string roomListStr = rooms.Count > 0
                ? string.Join(", ", rooms.Select(r => r.Name).Take(40))
                : "";

            string prompt =
                $"Hãy đọc ảnh {meterDesc}. " +
                (string.IsNullOrEmpty(roomListStr) ? "" : $"Danh sách mã phòng hợp lệ: [{roomListStr}]. ") +
                "Trả về DUY NHẤT JSON hợp lệ theo mẫu: " +
                "{\"reading\": <số nguyên hoặc null nếu không đọc được>, \"room_code\": <mã phòng nhìn thấy hoặc null>, \"confidence\": \"high\"|\"medium\"|\"low\", \"note\": \"<ghi chú ngắn tiếng Việt>\"}.";

            string? jsonReply = cfg.CloudProvider == "OpenAICompatible"
                ? await CallOpenAiCompatibleVisionAsync(base64, prompt, cfg, ct)
                : await CallGeminiVisionAsync(base64, prompt, cfg, ct);

            if (string.IsNullOrWhiteSpace(jsonReply))
                return null;

            string jsonBody = ExtractFirstJsonObject(jsonReply);
            using var doc = JsonDocument.Parse(jsonBody);
            var root = doc.RootElement;

            int? reading = null;
            if (root.TryGetProperty("reading", out var rEl))
            {
                if (rEl.ValueKind == JsonValueKind.Number && rEl.TryGetInt32(out int rv))
                    reading = rv;
                else if (rEl.ValueKind == JsonValueKind.String && int.TryParse(rEl.GetString(), out int rsv))
                    reading = rsv;
            }

            string? roomCode = root.TryGetProperty("room_code", out var rcEl) && rcEl.ValueKind == JsonValueKind.String
                ? rcEl.GetString()
                : null;
            string confRaw = root.TryGetProperty("confidence", out var cEl) && cEl.ValueKind == JsonValueKind.String
                ? (cEl.GetString() ?? "medium")
                : "medium";
            string note = root.TryGetProperty("note", out var nEl) && nEl.ValueKind == JsonValueKind.String
                ? (nEl.GetString() ?? string.Empty)
                : string.Empty;

            var matchedRoom = MeterOcrParser.MatchRoom(imagePath, roomCode ?? "", rooms, out string? matchedCode);
            string confVi = confRaw.ToLowerInvariant() switch
            {
                "high" => "Cao",
                "low" => "Thấp",
                _ => "Trung bình"
            };

            string engine = cfg.CloudProvider == "OpenAICompatible" ? "OpenAI Vision" : "Gemini Vision";
            return new MeterScanResult
            {
                Success = reading.HasValue,
                SuggestedReading = reading,
                MatchedRoomId = matchedRoom?.Id,
                DetectedRoomCode = matchedCode ?? roomCode,
                EngineUsed = engine,
                Confidence = confVi,
                RawText = jsonBody,
                Note = reading.HasValue
                    ? $"{engine} ({confVi}): {reading}" + (string.IsNullOrWhiteSpace(note) ? "" : $" — {note}")
                    : $"Cloud AI không đọc được số ({note})",
                IsWarning = !reading.HasValue
            };
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> CallGeminiVisionAsync(string base64Jpeg, string prompt, MeterOcrConfig cfg, CancellationToken ct)
    {
        string model = string.IsNullOrWhiteSpace(cfg.ModelName) ? "gemini-2.5-flash" : cfg.ModelName.Trim();
        string url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(cfg.ApiKey.Trim())}";

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new { inline_data = new { mime_type = "image/jpeg", data = base64Jpeg } }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.1,
                responseMimeType = "application/json"
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        using var resp = await SharedHttpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;

        string body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("candidates", out var cands) && cands.GetArrayLength() > 0)
        {
            var parts = cands[0].GetProperty("content").GetProperty("parts");
            if (parts.GetArrayLength() > 0 && parts[0].TryGetProperty("text", out var txt))
                return txt.GetString();
        }
        return null;
    }

    private static async Task<string?> CallOpenAiCompatibleVisionAsync(string base64Jpeg, string prompt, MeterOcrConfig cfg, CancellationToken ct)
    {
        string endpoint = string.IsNullOrWhiteSpace(cfg.CustomEndpoint)
            ? "https://api.openai.com/v1/chat/completions"
            : cfg.CustomEndpoint.Trim();
        string model = string.IsNullOrWhiteSpace(cfg.ModelName) ? "gpt-4o-mini" : cfg.ModelName.Trim();

        var payload = new
        {
            model,
            temperature = 0.1,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = prompt },
                        new { type = "image_url", image_url = new { url = $"data:image/jpeg;base64,{base64Jpeg}" } }
                    }
                }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", cfg.ApiKey.Trim());

        using var resp = await SharedHttpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;

        string body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
        {
            return choices[0].GetProperty("message").GetProperty("content").GetString();
        }
        return null;
    }

    private static byte[] EncodeResizedJpeg(string path, int maxDim)
    {
        using var img = Image.FromFile(path);
        ApplyExifOrientation(img);

        int longest = Math.Max(img.Width, img.Height);
        double scale = longest > maxDim ? (double)maxDim / longest : 1.0;
        int w = Math.Max(1, (int)Math.Round(img.Width * scale));
        int h = Math.Max(1, (int)Math.Round(img.Height * scale));

        using var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, 0, 0, w, h);
        }

        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Jpeg);
        return ms.ToArray();
    }

    private static string ExtractFirstJsonObject(string raw)
    {
        int start = raw.IndexOf('{');
        int end = raw.LastIndexOf('}');
        if (start >= 0 && end > start)
            return raw.Substring(start, end - start + 1);
        return raw;
    }
}

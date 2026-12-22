using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using Xunit;

namespace UniStayDesktop.Tests;

public class MeterOcrTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string? _prevConfigOverride;

    public MeterOcrTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"SoTro_MeterOcrTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _prevConfigOverride = MeterOcrService.ConfigPathOverride;
        MeterOcrService.ConfigPathOverride = Path.Combine(_tempDir, "meter-ocr-config.json");
    }

    public void Dispose()
    {
        MeterOcrService.ConfigPathOverride = _prevConfigOverride;
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void ParseReadingCandidate_DropsRedDecimalDigit_SpaceSeparated()
    {
        var res = MeterOcrParser.ParseReadingCandidate("P.102\n05596 3 kWh\n220V 50Hz", 5410, "Electric", "102");
        Assert.Equal(5596, res.Reading);
        Assert.Equal("Cao", res.Confidence);
    }

    [Fact]
    public void ParseReadingCandidate_DropsRedDecimalDigit_WhenSixDigitsMerged()
    {
        var res = MeterOcrParser.ParseReadingCandidate("055963", 5410, "Electric", null);
        Assert.Equal(5596, res.Reading);
    }

    [Fact]
    public void ParseReadingCandidate_NormalizesOcrLetterLookalikes()
    {
        var res = MeterOcrParser.ParseReadingCandidate("O5596.3", 5410, "Electric", null);
        Assert.Equal(5596, res.Reading);
    }

    [Fact]
    public void ParseReadingCandidate_IgnoresSerialAndVoltageNoise()
    {
        var res = MeterOcrParser.ParseReadingCandidate("No: 2024098765\n220V 10(40)A 50Hz\n22/12/2026\n1428", 1310, "Electric", null);
        Assert.Equal(1428, res.Reading);
    }

    [Fact]
    public void MatchRoom_PrefersLongerSpecificRoomNameFromOcrOrFilename()
    {
        var rooms = new List<Room>
        {
            new() { Id = 1, Name = "10" },
            new() { Id = 2, Name = "101" },
            new() { Id = 3, Name = "A02" }
        };

        var matchedOcr = MeterOcrParser.MatchRoom("photo_1.jpg", "P.101\n04512", rooms, out string? code1);
        Assert.Equal(2, matchedOcr?.Id);
        Assert.Equal("101", code1);

        var matchedFile = MeterOcrParser.MatchRoom(@"C:\temp\phong_A02_t12.png", "00421", rooms, out string? code2);
        Assert.Equal(3, matchedFile?.Id);
        Assert.Equal("A02", code2);
    }

    [Fact]
    public void SaveAndLoadConfig_RoundTripsCorrectly()
    {
        var cfg = new MeterOcrConfig
        {
            Mode = MeterOcrMode.AutoCloudWithOfflineFallback,
            CloudProvider = "Gemini",
            ApiKey = "test-key-123",
            ModelName = "gemini-2.5-flash"
        };
        MeterOcrService.SaveConfig(cfg);

        var loaded = MeterOcrService.LoadConfig();
        Assert.Equal(MeterOcrMode.AutoCloudWithOfflineFallback, loaded.Mode);
        Assert.Equal("Gemini", loaded.CloudProvider);
        Assert.Equal("test-key-123", loaded.ApiKey);
    }

    [Fact]
    public async Task ScanSingleAsync_OfflineCpuWindowsOcr_ReadsSyntheticMeterImageWithoutGpu()
    {
        MeterOcrService.SaveConfig(new MeterOcrConfig { Mode = MeterOcrMode.OfflineCpu });

        string imgPath = Path.Combine(_tempDir, "meter_sample.png");
        using (var bmp = new Bitmap(480, 200))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            using var tagFont = new Font("Arial", 22, FontStyle.Bold);
            using var digFont = new Font("Consolas", 34, FontStyle.Bold);
            g.DrawString("P.102", tagFont, Brushes.Black, 170, 14);
            g.FillRectangle(Brushes.Black, 50, 72, 380, 88);
            g.DrawString("05596 3", digFont, Brushes.White, 85, 88);
            bmp.Save(imgPath, ImageFormat.Png);
        }

        var rooms = new List<Room>
        {
            new() { Id = 10, Name = "101" },
            new() { Id = 20, Name = "102" }
        };
        var latest = new Dictionary<int, int>
        {
            { 10, 1200 },
            { 20, 5410 }
        };

        var res = await MeterOcrService.ScanSingleAsync(imgPath, rooms, latest, "Electric");
        Assert.True(res.Success, $"Expected OCR success but got: {res.Note} (raw: {res.RawText})");
        Assert.Equal(20, res.MatchedRoomId);
        Assert.Equal(5596, res.SuggestedReading);
    }
}


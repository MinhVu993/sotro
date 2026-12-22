using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using Xunit;

namespace UniStayDesktop.Tests;

public class AutoUpdateSecurityTests : IDisposable
{
    private readonly string _tempDir;

    public AutoUpdateSecurityTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"SoTro_UpdateTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public async Task CheckForUpdateAsync_RejectsPlainHttpFeed()
    {
        var svc = new AutoUpdateService();
        var res = await svc.CheckForUpdateAsync("http://insecure.example.com/update.json", "1.1.0");

        Assert.False(res.Success);
        Assert.Contains("HTTPS", res.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CheckForUpdateAsync_RejectsPlainHttpDownloadUrlInLocalManifest()
    {
        string manifestPath = Path.Combine(_tempDir, "update.json");
        File.WriteAllText(manifestPath, """
            {
              "version": "1.2.0",
              "releaseNotes": "Test",
              "mandatory": false,
              "winDownloadUrl": "http://insecure.example.com/app.zip",
              "winSha256": "ABCDEF"
            }
            """);

        var svc = new AutoUpdateService();
        var res = await svc.CheckForUpdateAsync(manifestPath, "1.1.0");

        Assert.False(res.Success);
        Assert.Contains("HTTPS", res.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DownloadAndVerifyPackageAsync_RejectsMissingSha256()
    {
        string pkgPath = Path.Combine(_tempDir, "pkg.zip");
        File.WriteAllText(pkgPath, "dummy zip content");

        var svc = new AutoUpdateService();
        var check = new UpdateCheckResult(true, true, "1.1.0", "1.2.0", "", false, pkgPath, ExpectedSha256: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DownloadAndVerifyPackageAsync(check));
    }

    [Fact]
    public async Task DownloadAndVerifyPackageAsync_VerifiesSha256AndRejectsMismatch()
    {
        string pkgPath = Path.Combine(_tempDir, "SoTro-v1.2.0-win-x64.zip");
        File.WriteAllBytes(pkgPath, Encoding.UTF8.GetBytes("PK_TEST_PACKAGE_BYTES_2026"));
        string validHash = await AutoUpdateService.ComputeFileSha256Async(pkgPath);

        var svc = new AutoUpdateService();

        // Valid hash succeeds
        var validCheck = new UpdateCheckResult(true, true, "1.1.0", "1.2.0", "Notes", false, pkgPath, validHash);
        string downloaded = await svc.DownloadAndVerifyPackageAsync(validCheck);
        Assert.True(File.Exists(downloaded));
        try { File.Delete(downloaded); } catch { }

        // Wrong hash fails
        var badCheck = new UpdateCheckResult(true, true, "1.1.0", "1.2.0", "Notes", false, pkgPath, new string('0', 64));
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DownloadAndVerifyPackageAsync(badCheck));
    }

    [Fact]
    public void VerifyManifestSignatureWithPublicKey_DetectsTampering()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(true);

        const string ver = "1.2.0";
        const string sha = "A1B2C3D4E5F6";
        byte[] payload = Encoding.UTF8.GetBytes(AutoUpdateService.BuildManifestSigningPayload(ver, sha, mandatory: true));
        string sig = LicenseService.ToBase64Url(ecdsa.SignData(payload, HashAlgorithmName.SHA256));

        Assert.True(AutoUpdateService.VerifyManifestSignatureWithPublicKey(ver, sha, true, sig, p.Q.X!, p.Q.Y!));
        Assert.False(AutoUpdateService.VerifyManifestSignatureWithPublicKey("1.2.1", sha, true, sig, p.Q.X!, p.Q.Y!));
        Assert.False(AutoUpdateService.VerifyManifestSignatureWithPublicKey(ver, "DEADBEEF", true, sig, p.Q.X!, p.Q.Y!));
        Assert.False(AutoUpdateService.VerifyManifestSignatureWithPublicKey(ver, sha, false, sig, p.Q.X!, p.Q.Y!));
    }
}

public class BusinessBillingTests
{
    private static Property DefaultMotelProperty() => new()
    {
        FirstHoursCount = 2,
        FirstHoursPrice = 80_000,
        ExtraHourPrice = 20_000,
        OvernightPrice = 180_000,
        DailyPrice = 250_000,
        RoundingMinutes = 15,
        OvernightCheckInHour = 21,
        OvernightCheckOutHour = 12,
        EarlyCheckInFeePerHour = 20_000,
        LateCheckOutFeePerHour = 20_000
    };

    [Fact]
    public void HourlyStay_HourlyRoundingRule_CalculatesAccurately()
    {
        var prop = DefaultMotelProperty();
        var checkIn = new DateTime(2026, 12, 22, 10, 0, 0);
        var stay = new HourlyStay { StayType = "Theo giờ", CheckInTime = checkIn };

        // 1h30m <= 2h first hours -> 80,000đ
        Assert.Equal(80_000m, stay.EstimateRoomCharge(prop, checkIn.AddMinutes(90)));
        // 2h14m (within 15m rounding tolerance) -> 80,000đ
        Assert.Equal(80_000m, stay.EstimateRoomCharge(prop, checkIn.AddHours(2).AddMinutes(14)));
        // 2h16m (exceeds 15m rounding tolerance -> 3h) -> 80,000 + 20,000 = 100,000đ
        Assert.Equal(100_000m, stay.EstimateRoomCharge(prop, checkIn.AddHours(2).AddMinutes(16)));
    }

    [Fact]
    public void HourlyStay_OvernightAcrossMidnight_CalculatesBaseAndSurcharges()
    {
        var prop = DefaultMotelProperty();
        // Normal overnight: 22:00 -> 10:00 next day
        var normalStay = new HourlyStay
        {
            StayType = "Qua đêm",
            CheckInTime = new DateTime(2026, 12, 22, 22, 0, 0)
        };
        Assert.Equal(180_000m, normalStay.EstimateRoomCharge(prop, new DateTime(2026, 12, 23, 10, 0, 0)));

        // Early check-in at 19:00 (2h before 21:00) + Late checkout at 14:00 (2h after 12:00)
        var surchargeStay = new HourlyStay
        {
            StayType = "Qua đêm",
            CheckInTime = new DateTime(2026, 12, 22, 19, 0, 0)
        };
        decimal surcharge = surchargeStay.EstimateSurcharge(prop, new DateTime(2026, 12, 23, 14, 0, 0), out string note);
        Assert.Equal(80_000m, surcharge); // 2h early * 20k + 2h late * 20k
        Assert.Contains("nhận sớm 2h", note);
        Assert.Contains("trả muộn 2h", note);
        Assert.Equal(260_000m, surchargeStay.EstimateRoomCharge(prop, new DateTime(2026, 12, 23, 14, 0, 0)));
    }

    [Fact]
    public void InvoiceAndMeterAndShiftHandover_CalculationsAreConsistent()
    {
        var inv = new Invoice
        {
            RoomRent = 3_500_000m,
            ElectricAmount = 580_000m,
            OtherFees = 330_000m,
            PaidAmount = 2_000_000m
        };
        Assert.Equal(4_410_000m, inv.TotalAmount);
        Assert.Equal(2_410_000m, inv.RemainingAmount);

        // Overpayment never yields negative remaining debt
        inv.PaidAmount = 5_000_000m;
        Assert.Equal(0m, inv.RemainingAmount);

        // Meter reading consumption clamps negative delta to 0
        var mNormal = new MeterReading { PreviousReading = 1000, CurrentReading = 1125 };
        Assert.Equal(125, mNormal.Consumption);
        var mLower = new MeterReading { PreviousReading = 1200, CurrentReading = 1100 };
        Assert.Equal(0, mLower.Consumption);

        // Shift handover expected cash & difference
        var shift = new ShiftHandover
        {
            OpeningCash = 500_000m,
            CashRevenue = 1_200_000m,
            TransferRevenue = 800_000m,
            CashExpenses = 150_000m,
            ActualClosingCash = 1_540_000m
        };
        Assert.Equal(1_550_000m, shift.ExpectedClosingCash);
        Assert.Equal(-10_000m, shift.Difference);
    }
}


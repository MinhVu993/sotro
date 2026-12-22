using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using Xunit;

namespace UniStayDesktop.Tests;

public class PasswordHasherTests
{
    [Fact]
    public void HashPassword_GeneratesUniqueSaltsAndVerifies()
    {
        string h1 = PasswordHasher.HashPassword("Secret@2026");
        string h2 = PasswordHasher.HashPassword("Secret@2026");

        Assert.NotEqual(h1, h2);
        Assert.True(PasswordHasher.IsHashed(h1));
        Assert.True(PasswordHasher.VerifyPassword("Secret@2026", h1, out bool needsRehash));
        Assert.False(needsRehash);
        Assert.False(PasswordHasher.VerifyPassword("WrongPass", h1, out _));
    }

    [Fact]
    public void VerifyPassword_LegacyPlainText_VerifiesAndFlagsRehash()
    {
        Assert.False(PasswordHasher.IsHashed("12345678"));
        Assert.True(PasswordHasher.VerifyPassword("12345678", "12345678", out bool needsRehash));
        Assert.True(needsRehash);
        Assert.False(PasswordHasher.VerifyPassword("wrong", "12345678", out _));
    }

    [Fact]
    public void VerifyPassword_MalformedHash_ReturnsFalse()
    {
        Assert.False(PasswordHasher.VerifyPassword("12345678", "PBKDF2$v1$invalid$salt$hash"));
        Assert.False(PasswordHasher.VerifyPassword("12345678", "PBKDF2$v1$100$notbase64$notbase64"));
        Assert.False(PasswordHasher.VerifyPassword("", "PBKDF2$v1$120000$aa$bb"));
    }

    [Fact]
    public void ValidatePasswordStrength_EnforcesMinimumLength()
    {
        Assert.False(PasswordHasher.ValidatePasswordStrength("12345", out _));
        Assert.False(PasswordHasher.ValidatePasswordStrength("", out _));
        Assert.True(PasswordHasher.ValidatePasswordStrength("123456", out string err));
        Assert.Equal(string.Empty, err);
    }
}

public class LicenseServiceTests
{
    private static (string Key, byte[] PubX, byte[] PubY) CreateSignedKey(string planCode, string yyyyMMdd, string hwId)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(true);
        byte[] payloadBytes = Encoding.UTF8.GetBytes($"{planCode}|{yyyyMMdd}|{hwId}");
        byte[] sigBytes = ecdsa.SignData(payloadBytes, HashAlgorithmName.SHA256);
        string key = $"ST2.{LicenseService.ToBase64Url(payloadBytes)}.{LicenseService.ToBase64Url(sigBytes)}";
        return (key, p.Q.X!, p.Q.Y!);
    }

    [Fact]
    public void TryVerifyKeyWithPublicKey_ValidMachineKey_Succeeds()
    {
        var (key, pubX, pubY) = CreateSignedKey("ST1Y", "20281231", "STHW-AAAA-BBBB-CCCC");

        bool ok = LicenseService.TryVerifyKeyWithPublicKey(key, "STHW-AAAA-BBBB-CCCC", pubX, pubY, out string plan, out DateTime expiry);

        Assert.True(ok);
        Assert.Equal("Gói Kinh doanh 1 Năm", plan);
        Assert.Equal(new DateTime(2028, 12, 31), expiry);
    }

    [Fact]
    public void TryVerifyKeyWithPublicKey_AllMachinesKey_SucceedsOnAnyMachine()
    {
        var (key, pubX, pubY) = CreateSignedKey("STPR", "20991231", "ALL-MACHINES");

        bool ok = LicenseService.TryVerifyKeyWithPublicKey(key, "STHW-9999-8888-7777", pubX, pubY, out string plan, out DateTime expiry);

        Assert.True(ok);
        Assert.Equal("Gói Thương mại Vĩnh viễn", plan);
        Assert.Equal(new DateTime(2099, 12, 31), expiry);
    }

    [Fact]
    public void TryVerifyKeyWithPublicKey_WrongMachine_Fails()
    {
        var (key, pubX, pubY) = CreateSignedKey("ST1Y", "20281231", "STHW-AAAA-BBBB-CCCC");

        bool ok = LicenseService.TryVerifyKeyWithPublicKey(key, "STHW-1111-2222-3333", pubX, pubY, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryVerifyKeyWithPublicKey_TamperedPayload_Fails()
    {
        var (key, pubX, pubY) = CreateSignedKey("ST6M", "20270601", "STHW-AAAA-BBBB-CCCC");
        var parts = key.Split('.');
        string fakePayload = LicenseService.ToBase64Url(Encoding.UTF8.GetBytes("STPR|20991231|STHW-AAAA-BBBB-CCCC"));
        string tampered = $"ST2.{fakePayload}.{parts[2]}";

        bool ok = LicenseService.TryVerifyKeyWithPublicKey(tampered, "STHW-AAAA-BBBB-CCCC", pubX, pubY, out _, out _);

        Assert.False(ok);
    }

    [Fact]
    public void TryVerifyKeyWithPublicKey_LegacyHmacFormat_Rejected()
    {
        var (_, pubX, pubY) = CreateSignedKey("ST1Y", "20281231", "STHW-AAAA-BBBB-CCCC");
        bool ok = LicenseService.TryVerifyKeyWithPublicKey("ST1Y-20281231-ABCD-EF12", "STHW-AAAA-BBBB-CCCC", pubX, pubY, out _, out _);
        Assert.False(ok);
    }

    [Fact]
    public void TryVerifyKey_EmbeddedPublicKey_VerifiesPowerShellGeneratedKey()
    {
        // Key generated offline by installer/generate-license.ps1 for STHW-1234-5678-9ABC (1Year -> 2027-12-22)
        const string psGeneratedKey = "ST2.U1QxWXwyMDI3MTIyMnxTVEhXLTEyMzQtNTY3OC05QUJD.pIVAwWkx2W74aONeBn17ZaqZRUJ0m8QD589LKAo_nqbb9GROQXZ4R1fEu2PupmLicO7RUbd5CXKUlUVVdU9ZPg";

        bool ok = LicenseService.TryVerifyKey(psGeneratedKey, "STHW-1234-5678-9ABC", out string plan, out DateTime expiry);

        Assert.True(ok);
        Assert.Equal("Gói Kinh doanh 1 Năm", plan);
        Assert.Equal(new DateTime(2027, 12, 22), expiry);

        // Wrong machine must still fail
        Assert.False(LicenseService.TryVerifyKey(psGeneratedKey, "STHW-0000-0000-0000", out _, out _));
    }
}

public class SessionAndAuthorizationTests
{
    [Fact]
    public void BruteForceLockout_LocksAfterFiveFailuresAndResets()
    {
        SessionService.ClearAllLoginFailures();
        const string phone = "0900111222";
        var t0 = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

        for (int i = 1; i <= 4; i++)
        {
            var (count, lockout) = SessionService.RecordFailedLogin(phone, t0);
            Assert.Equal(i, count);
            Assert.Equal(TimeSpan.Zero, lockout);
            Assert.True(SessionService.CheckLoginAllowed(phone, out _, t0));
        }

        var (count5, lockout5) = SessionService.RecordFailedLogin(phone, t0);
        Assert.Equal(5, count5);
        Assert.Equal(TimeSpan.FromSeconds(60), lockout5);
        Assert.False(SessionService.CheckLoginAllowed(phone, out var remaining, t0.AddSeconds(10)));
        Assert.Equal(TimeSpan.FromSeconds(50), remaining);

        // Allowed again after lockout expires
        Assert.True(SessionService.CheckLoginAllowed(phone, out _, t0.AddSeconds(61)));

        SessionService.ResetLoginFailures(phone);
        Assert.True(SessionService.CheckLoginAllowed(phone, out _, t0));
    }

    [Fact]
    public void RolePermissions_EnforceSeparationOfDuties()
    {
        Assert.True(SessionService.HasPermission("Chủ nhà", AppPermission.ManageStaff));
        Assert.True(SessionService.HasPermission("Chủ nhà", AppPermission.ManageSettings));

        Assert.True(SessionService.HasPermission("Kế toán", AppPermission.ManageInvoices));
        Assert.True(SessionService.HasPermission("Kế toán", AppPermission.ViewRevenue));
        Assert.False(SessionService.HasPermission("Kế toán", AppPermission.ManageStaff));
        Assert.False(SessionService.HasPermission("Kế toán", AppPermission.ManageSettings));
        Assert.False(SessionService.HasPermission("Kế toán", AppPermission.ManageRooms));

        Assert.True(SessionService.HasPermission("Vận hành", AppPermission.ManageRooms));
        Assert.True(SessionService.HasPermission("Vận hành", AppPermission.ManageTenants));
        Assert.False(SessionService.HasPermission("Vận hành", AppPermission.ManageInvoices));
        Assert.False(SessionService.HasPermission("Vận hành", AppPermission.ViewRevenue));
        Assert.False(SessionService.HasPermission("Vận hành", AppPermission.ManageStaff));
    }

    [Fact]
    public void PropertyScoping_RestrictsNonOwnerToAssignedProperties()
    {
        var props = new List<Property>
        {
            new() { Id = 1, Name = "Nhà trọ Hoàng Gia", Code = "NT" },
            new() { Id = 2, Name = "Căn hộ dịch vụ Sunrise", Code = "SR" },
            new() { Id = 3, Name = "Nhà nghỉ Bình Minh", Code = "BM" }
        };

        // Chủ nhà sees all regardless of AssignedProperties
        var ownerList = SessionService.FilterAllowedProperties(props, "Chủ nhà", "Nhà trọ Hoàng Gia");
        Assert.Equal(3, ownerList.Count);

        // Kế toán assigned 1 property only sees that property
        var accountantList = SessionService.FilterAllowedProperties(props, "Kế toán", "Nhà trọ Hoàng Gia");
        Assert.Single(accountantList);
        Assert.Equal("Nhà trọ Hoàng Gia", accountantList[0].Name);

        // Vận hành assigned multiple properties via comma/code
        var opsList = SessionService.FilterAllowedProperties(props, "Vận hành", "Nhà trọ Hoàng Gia, BM");
        Assert.Equal(2, opsList.Count);
        Assert.DoesNotContain(opsList, p => p.Name == "Căn hộ dịch vụ Sunrise");
    }
}

public class AuditServiceSecurityTests
{
    [Fact]
    public void MaskHelpers_HideSensitiveMiddleCharacters()
    {
        Assert.Equal("090****567", AuditService.MaskPhone("0901234567"));
        Assert.Equal("079******345", AuditService.MaskIdCard("079200012345"));
        string maskedLic = AuditService.MaskLicenseKey("ST2.abcdef1234567890.xyz987654321");
        Assert.DoesNotContain("abcdef1234567890", maskedLic);
        Assert.Contains("...", maskedLic);
    }

    [Fact]
    public void CsvCell_NeutralizesFormulaInjectionAndEscapesQuotes()
    {
        Assert.Equal("\"'=CMD|' /C calc'!A0\"", AuditService.CsvCell("=CMD|' /C calc'!A0"));
        Assert.Equal("\"'+1+2\"", AuditService.CsvCell("+1+2"));
        Assert.Equal("\"'-SUM(A1:A2)\"", AuditService.CsvCell("-SUM(A1:A2)"));
        Assert.Equal("\"'@SUM(1,2)\"", AuditService.CsvCell("@SUM(1,2)"));
        Assert.Equal("\"Phòng \"\"101\"\"\"", AuditService.CsvCell("Phòng \"101\""));
    }
}

using System;
using System.IO;
using UniStayDesktop.Data;
using UniStayDesktop.Models;
using UniStayDesktop.Services;
using Xunit;

namespace UniStayDesktop.Tests;

public class RegressionTests
{
    [Fact]
    public void BillingCalculator_Evn6TierAndFixed_CalculatesAccurately()
    {
        var fixedProp = new Property
        {
            ElectricPricingMode = "Đơn giá cố định",
            ElectricUnitPrice = 4000m
        };
        Assert.Equal(400_000m, BillingCalculator.CalculateElectricAmount(100, fixedProp));

        var tierProp = new Property
        {
            ElectricPricingMode = "Bậc thang EVN (6 bậc)",
            ElectricUnitPrice = 4000m
        };
        // 50 * 1893 = 94,650
        Assert.Equal(94_650m, BillingCalculator.CalculateElectricAmount(50, tierProp));
        // 50*1893 + 50*1956 + 100*2271 + 50*2860 = 94,650 + 97,800 + 227,100 + 143,000 = 562,550
        Assert.Equal(562_550m, BillingCalculator.CalculateElectricAmount(250, tierProp));
        Assert.Equal(0m, BillingCalculator.CalculateElectricAmount(0, tierProp));
    }

    [Fact]
    public void Invoice_CancelledStatus_ZeroesRemainingDebt()
    {
        var inv = new Invoice
        {
            RoomRent = 3_500_000m,
            ElectricAmount = 400_000m,
            OtherFees = 230_000m,
            PaidAmount = 0m,
            Status = InvoiceStatus.Unpaid
        };
        Assert.Equal(4_130_000m, inv.RemainingAmount);

        inv.Status = InvoiceStatus.Cancelled;
        Assert.Equal(0m, inv.RemainingAmount);
        Assert.Equal("Đã huỷ", inv.StatusLabel);
    }

    [Fact]
    public void Invoice_FeeSnapshot_PreservesHistoricalBreakdown()
    {
        var inv = new Invoice
        {
            WaterAmount = 100_000m,
            WifiAmount = 100_000m,
            TrashAmount = 30_000m,
            ParkingAmount = 120_000m
        };
        Assert.True(inv.HasFeeSnapshot);

        var legacyInv = new Invoice { OtherFees = 330_000m };
        Assert.False(legacyInv.HasFeeSnapshot);
    }

    [Fact]
    public void SessionService_EnsureActionAllowed_BlocksUnauthorizedRoleWhenAuthenticated()
    {
        SessionService.StartSession(new StaffMember
        {
            Id = 99,
            FullName = "Vận hành Test",
            Phone = "0909000999",
            Role = "Vận hành",
            AssignedProperties = "Nhà trọ Hoàng Gia"
        });

        try
        {
            Assert.True(SessionService.EnsureActionAllowed(AppPermission.ManageRooms, 1));
            Assert.False(SessionService.EnsureActionAllowed(AppPermission.ManageInvoices, 1));
            Assert.False(SessionService.EnsureActionAllowed(AppPermission.ManageProperties, 1));
            Assert.False(SessionService.EnsureActionAllowed(AppPermission.ManageStaff, 1));
        }
        finally
        {
            SessionService.EndSession();
        }
    }

    [Fact]
    public void DatabaseMigrator_V3_AddsPaymentsAndInvoiceSnapshotColumns()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"SoTro_V3_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        string dbPath = Path.Combine(tempRoot, "v3_test.db");

        try
        {
            AppDbContext.CustomDbPathOverride = dbPath;
            DbSeeder.Initialize();

            Assert.Equal(DatabaseMigrator.LatestSchemaVersion, DatabaseMigrator.GetSchemaVersion(dbPath));
            Assert.True(DatabaseMigrator.CheckIntegrity(dbPath, out _));

            using var db = new AppDbContext();
            var inv = new Invoice
            {
                PropertyId = 1,
                RoomId = 1,
                TenantName = "Snapshot Test",
                Period = "12/2026",
                RoomRent = 3000000m,
                WaterAmount = 100000m,
                WifiAmount = 100000m,
                TrashAmount = 30000m,
                ParkingAmount = 100000m,
                OtherFees = 330000m
            };
            db.Invoices.Add(inv);
            db.SaveChanges();

            db.Payments.Add(new Payment
            {
                PropertyId = 1,
                InvoiceId = inv.Id,
                Amount = 1000000m,
                Method = "Chuyển khoản",
                RecordedBy = "QA"
            });
            db.SaveChanges();

            Assert.Equal(1, System.Linq.Enumerable.Count(db.Payments));
        }
        finally
        {
            AppDbContext.CustomDbPathOverride = null;
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(tempRoot, true); } catch { }
        }
    }
}

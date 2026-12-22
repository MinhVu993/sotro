using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UniStayDesktop.Models;
using UniStayDesktop.Services;

namespace UniStayDesktop.Data;

public class AppDbContext : DbContext
{
    public DbSet<Property> Properties => Set<Property>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Roommate> Roommates => Set<Roommate>();
    public DbSet<SafetyCheckItem> SafetyChecks => Set<SafetyCheckItem>();
    public DbSet<MeterReading> MeterReadings => Set<MeterReading>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Contract> Contracts => Set<Contract>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<MaintenanceTicket> MaintenanceTickets => Set<MaintenanceTicket>();
    public DbSet<RoomBooking> RoomBookings => Set<RoomBooking>();
    public DbSet<PriceHistory> PriceHistories => Set<PriceHistory>();
    public DbSet<HourlyStay> HourlyStays => Set<HourlyStay>();
    public DbSet<MinibarItem> MinibarItems => Set<MinibarItem>();
    public DbSet<ShiftHandover> ShiftHandovers => Set<ShiftHandover>();
    public DbSet<BlacklistedGuest> BlacklistedGuests => Set<BlacklistedGuest>();
    public DbSet<RoomAsset> RoomAssets => Set<RoomAsset>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SchemaVersion> SchemaVersions => Set<SchemaVersion>();

    /// <summary>
    /// Cho phép bộ kiểm thử tự động ghi đè đường dẫn DB sang thư mục tạm độc lập.
    /// </summary>
    public static string? CustomDbPathOverride { get; set; }

    public static string DefaultDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SoTro",
        "Data");

    public static string LegacyDbPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "unistay.db");

    public static string DbPath => !string.IsNullOrWhiteSpace(CustomDbPathOverride)
        ? CustomDbPathOverride!
        : Path.Combine(DefaultDataDirectory, "unistay.db");

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        var dir = Path.GetDirectoryName(DbPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        optionsBuilder.UseSqlite($"Data Source={DbPath}");
    }
}

public static class DbSeeder
{
    public static bool EnsureDatabaseLocationReady(string? legacyPath = null, string? targetPath = null)
    {
        string src = legacyPath ?? AppDbContext.LegacyDbPath;
        string dst = targetPath ?? AppDbContext.DbPath;

        string? dstDir = Path.GetDirectoryName(dst);
        if (!string.IsNullOrEmpty(dstDir))
            Directory.CreateDirectory(dstDir);

        // Nếu DB mới đã tồn tại hoặc không có DB cũ tại thư mục cài đặt -> không cần di chuyển
        if (File.Exists(dst) || !File.Exists(src) ||
            string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string tempDst = dst + ".migrating.tmp";
        try
        {
            if (File.Exists(tempDst)) File.Delete(tempDst);

            // Sao chép an toàn bằng SQLite Online Backup API (giữ nguyên file cũ làm bản dự phòng)
            var srcCsb = new SqliteConnectionStringBuilder { DataSource = src, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
            var dstCsb = new SqliteConnectionStringBuilder { DataSource = tempDst, Pooling = false };
            using (var srcConn = new SqliteConnection(srcCsb.ToString()))
            using (var dstConn = new SqliteConnection(dstCsb.ToString()))
            {
                srcConn.Open();
                dstConn.Open();
                srcConn.BackupDatabase(dstConn);
            }

            if (!DatabaseMigrator.CheckIntegrity(tempDst, out _))
            {
                try { File.Delete(tempDst); } catch { }
                return false;
            }

            File.Move(tempDst, dst);
            return true;
        }
        catch
        {
            try { if (File.Exists(tempDst)) File.Delete(tempDst); } catch { }
            return false;
        }
    }

    public static void Initialize()
    {
        if (string.IsNullOrWhiteSpace(AppDbContext.CustomDbPathOverride))
        {
            EnsureDatabaseLocationReady();
        }

        bool existedBefore = File.Exists(AppDbContext.DbPath) && new FileInfo(AppDbContext.DbPath).Length > 0;

        using (var db = new AppDbContext())
        {
            db.Database.EnsureCreated();
        }

        // Chạy migration có quản lý phiên bản (SchemaVersions) + backup trước migration nếu là DB cũ
        DatabaseMigrator.RunMigrations(AppDbContext.DbPath, existedBefore
            ? () => AutoBackupService.RunBackupNow(out string p, out _, label: "PreMigration") ? p : null
            : null);

        using var seedDb = new AppDbContext();
        if (!seedDb.Properties.Any())
        {
            var prop1 = new Property
            {
                Name = "Nhà trọ Hoàng Gia",
                Code = "NT",
                Address = "128 Nguyễn Văn Cừ, Quận 5, TP.HCM",
                ElectricUnitPrice = 4000,
                WaterUnitPrice = 100000,
                WifiFee = 100000,
                TrashFee = 30000,
                ParkingFeePerVehicle = 100000,
                BankName = "Vietcombank",
                BankAccountNumber = "1029384756",
                BankAccountHolder = "NGUYEN HOANG GIA"
            };

            var prop2 = new Property
            {
                Name = "Căn hộ dịch vụ Sunrise",
                Code = "SR",
                Address = "45 Lê Văn Việt, TP. Thủ Đức, TP.HCM",
                ElectricUnitPrice = 3800,
                WaterUnitPrice = 120000,
                WifiFee = 100000,
                TrashFee = 30000,
                ParkingFeePerVehicle = 120000,
                BankName = "Techcombank",
                BankAccountNumber = "1903456789012",
                BankAccountHolder = "NGUYEN HOANG GIA"
            };

            seedDb.Properties.AddRange(prop1, prop2);
            seedDb.SaveChanges();

            var rooms = new[]
            {
                new Room { PropertyId = prop1.Id, Name = "101", Floor = 1, MonthlyRent = 3500000, Deposit = 3500000, AreaSqm = 22, MaxOccupants = 2, Amenities = "Máy lạnh, Tủ lạnh, Giường nệm", Status = RoomStatus.Occupied },
                new Room { PropertyId = prop1.Id, Name = "102", Floor = 1, MonthlyRent = 3500000, Deposit = 3500000, AreaSqm = 22, MaxOccupants = 2, Amenities = "Máy lạnh, Giường nệm", Status = RoomStatus.Occupied },
                new Room { PropertyId = prop1.Id, Name = "103", Floor = 1, MonthlyRent = 3200000, Deposit = 3200000, AreaSqm = 20, MaxOccupants = 2, Amenities = "Quạt trần, Gác lửng", Status = RoomStatus.Vacant },
                new Room { PropertyId = prop1.Id, Name = "104", Floor = 1, MonthlyRent = 3800000, Deposit = 3800000, AreaSqm = 25, MaxOccupants = 3, Amenities = "Máy lạnh, Tủ lạnh, Máy nước nóng", Status = RoomStatus.Occupied },
                new Room { PropertyId = prop1.Id, Name = "201", Floor = 2, MonthlyRent = 3600000, Deposit = 3600000, AreaSqm = 22, MaxOccupants = 2, Amenities = "Máy lạnh, Ban công", Status = RoomStatus.Occupied },
                new Room { PropertyId = prop1.Id, Name = "202", Floor = 2, MonthlyRent = 3600000, Deposit = 3600000, AreaSqm = 22, MaxOccupants = 2, Amenities = "Máy lạnh, Ban công", Status = RoomStatus.Maintenance },
                new Room { PropertyId = prop1.Id, Name = "203", Floor = 2, MonthlyRent = 4000000, Deposit = 4000000, AreaSqm = 28, MaxOccupants = 3, Amenities = "Full nội thất", Status = RoomStatus.Occupied },
                new Room { PropertyId = prop1.Id, Name = "204", Floor = 2, MonthlyRent = 3400000, Deposit = 3400000, AreaSqm = 20, MaxOccupants = 2, Amenities = "Quạt trần", Status = RoomStatus.Vacant },

                new Room { PropertyId = prop2.Id, Name = "A01", Floor = 1, MonthlyRent = 5500000, Deposit = 5500000, AreaSqm = 32, MaxOccupants = 2, Amenities = "Full nội thất cao cấp", Status = RoomStatus.Occupied },
                new Room { PropertyId = prop2.Id, Name = "A02", Floor = 1, MonthlyRent = 5200000, Deposit = 5200000, AreaSqm = 30, MaxOccupants = 2, Amenities = "Full nội thất cao cấp", Status = RoomStatus.Vacant },
            };
            seedDb.Rooms.AddRange(rooms);
            seedDb.SaveChanges();

            var tenants = new[]
            {
                new Tenant { PropertyId = prop1.Id, RoomId = rooms[0].Id, FullName = "Nguyễn Minh Anh", Phone = "0901234567", DateOfBirth = new DateTime(2000, 5, 12), Gender = "Nữ", IdCardNumber = "079200012345", LicensePlates = "59X1-234.56", EmergencyContact = "0909111222 (Mẹ)", OccupantsCount = 2, VehiclesCount = 2, MoveInDate = new DateTime(2026, 2, 1), TemporaryResidenceRegistered = true, TempResidenceExpiry = new DateTime(2028, 2, 1), HasActiveContract = true },
                new Tenant { PropertyId = prop1.Id, RoomId = rooms[1].Id, FullName = "Trần Quốc Bảo", Phone = "0912345678", DateOfBirth = new DateTime(1999, 8, 20), Gender = "Nam", IdCardNumber = "079199054321", LicensePlates = "59G2-556.78", EmergencyContact = "0918333444 (Anh)", OccupantsCount = 1, VehiclesCount = 1, MoveInDate = new DateTime(2026, 4, 15), TemporaryResidenceRegistered = true, TempResidenceExpiry = new DateTime(2027, 1, 15), HasActiveContract = true },
                new Tenant { PropertyId = prop1.Id, RoomId = rooms[3].Id, FullName = "Lê Thị Thu Hà", Phone = "0987654321", DateOfBirth = new DateTime(2001, 11, 3), Gender = "Nữ", IdCardNumber = "079301098765", LicensePlates = "59D1-998.12", OccupantsCount = 2, VehiclesCount = 1, MoveInDate = new DateTime(2026, 6, 1), TemporaryResidenceRegistered = false, HasActiveContract = true },
                new Tenant { PropertyId = prop1.Id, RoomId = rooms[4].Id, FullName = "Phạm Đức Huy", Phone = "0934567890", DateOfBirth = new DateTime(1998, 3, 18), Gender = "Nam", IdCardNumber = "079198011223", LicensePlates = "59P2-112.23", OccupantsCount = 1, VehiclesCount = 1, MoveInDate = new DateTime(2026, 1, 10), TemporaryResidenceRegistered = true, TempResidenceExpiry = new DateTime(2028, 1, 10), HasActiveContract = true },
                new Tenant { PropertyId = prop1.Id, RoomId = rooms[6].Id, FullName = "Hoàng Gia Linh", Phone = "0978123456", DateOfBirth = new DateTime(2002, 7, 25), Gender = "Nữ", IdCardNumber = "079302033445", OccupantsCount = 3, VehiclesCount = 2, MoveInDate = new DateTime(2026, 8, 1), TemporaryResidenceRegistered = false, HasActiveContract = false },
                new Tenant { PropertyId = prop2.Id, RoomId = rooms[8].Id, FullName = "Võ Thanh Tùng", Phone = "0909888777", DateOfBirth = new DateTime(1997, 9, 9), Gender = "Nam", IdCardNumber = "079197077889", LicensePlates = "59T1-778.89", OccupantsCount = 2, VehiclesCount = 1, MoveInDate = new DateTime(2026, 5, 1), TemporaryResidenceRegistered = true, TempResidenceExpiry = new DateTime(2028, 5, 1), HasActiveContract = true },
            };
            seedDb.Tenants.AddRange(tenants);
            seedDb.SaveChanges();

            var readings = new[]
            {
                new MeterReading { PropertyId = prop1.Id, RoomId = rooms[0].Id, Period = "12/2026", PreviousReading = 1420, CurrentReading = 1565, Status = "Đã lưu" },
                new MeterReading { PropertyId = prop1.Id, RoomId = rooms[1].Id, Period = "12/2026", PreviousReading = 980, CurrentReading = 1090, Status = "Đã lưu" },
                new MeterReading { PropertyId = prop1.Id, RoomId = rooms[3].Id, Period = "12/2026", PreviousReading = 2100, CurrentReading = 2295, Status = "Đã lưu", WarningNote = "Tăng 24% so với kỳ trước" },
                new MeterReading { PropertyId = prop1.Id, RoomId = rooms[4].Id, Period = "12/2026", PreviousReading = 840, CurrentReading = 935, Status = "Đã lưu" },
                new MeterReading { PropertyId = prop1.Id, RoomId = rooms[6].Id, Period = "12/2026", PreviousReading = 1650, CurrentReading = 1860, Status = "Chờ duyệt" },
            };
            seedDb.MeterReadings.AddRange(readings);

            var invoices = new[]
            {
                new Invoice { PropertyId = prop1.Id, RoomId = rooms[0].Id, TenantName = "Nguyễn Minh Anh", Period = "12/2026", RoomRent = 3500000, ElectricKwh = 145, ElectricAmount = 580000, OtherFees = 330000, PaidAmount = 4410000, DueDate = new DateTime(2026, 12, 10), SentToTenant = true, Status = InvoiceStatus.Paid },
                new Invoice { PropertyId = prop1.Id, RoomId = rooms[1].Id, TenantName = "Trần Quốc Bảo", Period = "12/2026", RoomRent = 3500000, ElectricKwh = 110, ElectricAmount = 440000, OtherFees = 230000, PaidAmount = 4170000, DueDate = new DateTime(2026, 12, 10), SentToTenant = true, Status = InvoiceStatus.Paid },
                new Invoice { PropertyId = prop1.Id, RoomId = rooms[3].Id, TenantName = "Lê Thị Thu Hà", Period = "12/2026", RoomRent = 3800000, ElectricKwh = 195, ElectricAmount = 780000, OtherFees = 330000, PaidAmount = 2500000, DueDate = new DateTime(2026, 12, 10), SentToTenant = true, Status = InvoiceStatus.Partial },
                new Invoice { PropertyId = prop1.Id, RoomId = rooms[4].Id, TenantName = "Phạm Đức Huy", Period = "12/2026", RoomRent = 3600000, ElectricKwh = 95, ElectricAmount = 380000, OtherFees = 230000, PaidAmount = 0, DueDate = new DateTime(2026, 12, 12), SentToTenant = true, Status = InvoiceStatus.Unpaid },
                new Invoice { PropertyId = prop1.Id, RoomId = rooms[6].Id, TenantName = "Hoàng Gia Linh", Period = "12/2026", RoomRent = 4000000, ElectricKwh = 210, ElectricAmount = 840000, OtherFees = 430000, PaidAmount = 0, DueDate = new DateTime(2026, 12, 15), SentToTenant = false, Status = InvoiceStatus.Unpaid },
            };
            seedDb.Invoices.AddRange(invoices);

            var contracts = new[]
            {
                new Contract { PropertyId = prop1.Id, Code = "HD-2026-101", RoomName = "101", TenantName = "Nguyễn Minh Anh", StartDate = new DateTime(2026, 2, 1), EndDate = new DateTime(2027, 2, 1), MonthlyRent = 3500000, LandlordSigned = true, TenantOtpSigned = true, Status = "Sắp hết hạn" },
                new Contract { PropertyId = prop1.Id, Code = "HD-2026-102", RoomName = "102", TenantName = "Trần Quốc Bảo", StartDate = new DateTime(2026, 4, 15), EndDate = new DateTime(2027, 4, 15), MonthlyRent = 3500000, LandlordSigned = true, TenantOtpSigned = true, Status = "Hiệu lực" },
                new Contract { PropertyId = prop1.Id, Code = "HD-2026-104", RoomName = "104", TenantName = "Lê Thị Thu Hà", StartDate = new DateTime(2026, 6, 1), EndDate = new DateTime(2027, 6, 1), MonthlyRent = 3800000, LandlordSigned = true, TenantOtpSigned = true, Status = "Hiệu lực" },
                new Contract { PropertyId = prop1.Id, Code = "HD-2026-203", RoomName = "203", TenantName = "Hoàng Gia Linh", StartDate = new DateTime(2026, 12, 1), EndDate = new DateTime(2027, 12, 1), MonthlyRent = 4000000, LandlordSigned = true, TenantOtpSigned = false, Status = "Chờ ký" },
            };
            seedDb.Contracts.AddRange(contracts);

            var staff = new[]
            {
                new StaffMember { FullName = "Nguyễn Hoàng Gia (Chủ nhà)", Phone = "0911112119", Password = PasswordHasher.HashPassword("12345678"), Role = "Chủ nhà", AssignedProperties = "Tất cả cơ sở", LastLogin = DateTime.Now },
                new StaffMember { FullName = "Trần Mỹ Duyên", Phone = "0908111222", Password = PasswordHasher.HashPassword("12345678"), Role = "Kế toán", AssignedProperties = "Nhà trọ Hoàng Gia", LastLogin = DateTime.Now.AddHours(-3) },
            };
            seedDb.StaffMembers.AddRange(staff);

            seedDb.SaveChanges();
        }

        // Chuyển đổi toàn bộ mật khẩu plain-text cũ sang PBKDF2-SHA256 an toàn
        MigratePlainTextPasswords(seedDb);

        // Seed PCCC & ANTT checklist and default Minibar / RoomAssets for any property that doesn't have them yet
        foreach (var prop in seedDb.Properties.ToList())
        {
            EnsureSafetyChecklist(seedDb, prop.Id);
            EnsureMinibarDefaults(seedDb, prop.Id);
            EnsureRoomAssetsDefaults(seedDb, prop.Id);
        }
    }

    public static void EnsureMinibarDefaults(AppDbContext db, int propertyId)
    {
        if (db.MinibarItems.Any(m => m.PropertyId == propertyId)) return;
        db.MinibarItems.AddRange(
            new MinibarItem { PropertyId = propertyId, Name = "Nước suối Aquafina 500ml", Unit = "Chai", UnitPrice = 10000, StockQty = 48, MinStockAlert = 10 },
            new MinibarItem { PropertyId = propertyId, Name = "Bò húc RedBull", Unit = "Lon", UnitPrice = 18000, StockQty = 24, MinStockAlert = 6 },
            new MinibarItem { PropertyId = propertyId, Name = "Coca-Cola / Pepsi", Unit = "Lon", UnitPrice = 15000, StockQty = 24, MinStockAlert = 6 },
            new MinibarItem { PropertyId = propertyId, Name = "Trà xanh C2 / Ô Long", Unit = "Chai", UnitPrice = 15000, StockQty = 24, MinStockAlert = 6 },
            new MinibarItem { PropertyId = propertyId, Name = "Mì ly Hảo Hảo / Modern", Unit = "Ly", UnitPrice = 15000, StockQty = 20, MinStockAlert = 5 },
            new MinibarItem { PropertyId = propertyId, Name = "Khăn lạnh cao cấp", Unit = "Cái", UnitPrice = 5000, StockQty = 50, MinStockAlert = 10 },
            new MinibarItem { PropertyId = propertyId, Name = "Giặt sấy quần áo", Unit = "Lượt", UnitPrice = 35000, StockQty = 999, MinStockAlert = 0 }
        );
        db.SaveChanges();
    }

    public static void EnsureRoomAssetsDefaults(AppDbContext db, int propertyId)
    {
        if (db.RoomAssets.Any(a => a.PropertyId == propertyId)) return;
        var rooms = db.Rooms.Where(r => r.PropertyId == propertyId).Take(12).ToList();
        foreach (var r in rooms)
        {
            db.RoomAssets.Add(new RoomAsset
            {
                PropertyId = propertyId,
                RoomId = r.Id,
                AssetName = "Chìa khoá phòng & Thẻ cổng",
                Quantity = 2,
                Condition = "Tốt",
                CompensationValue = 100000,
                Note = "Bàn giao đủ 2 bộ khi nhận phòng"
            });
            if (r.Amenities.Contains("Máy lạnh", StringComparison.OrdinalIgnoreCase) || r.MonthlyRent >= 3400000)
            {
                db.RoomAssets.Add(new RoomAsset
                {
                    PropertyId = propertyId,
                    RoomId = r.Id,
                    AssetName = "Máy lạnh Inverter 1HP + Remote",
                    Quantity = 1,
                    Condition = "Tốt",
                    CompensationValue = 5500000,
                    Note = "Đã vệ sinh sạch, hoạt động êm"
                });
            }
            if (r.Amenities.Contains("Tủ lạnh", StringComparison.OrdinalIgnoreCase) || r.Amenities.Contains("Full", StringComparison.OrdinalIgnoreCase))
            {
                db.RoomAssets.Add(new RoomAsset
                {
                    PropertyId = propertyId,
                    RoomId = r.Id,
                    AssetName = "Tủ lạnh 120L",
                    Quantity = 1,
                    Condition = "Tốt",
                    CompensationValue = 2800000
                });
            }
        }
        db.SaveChanges();
    }

    public static void EnsureSafetyChecklist(AppDbContext db, int propertyId)
    {
        if (db.SafetyChecks.Any(s => s.PropertyId == propertyId)) return;

        var items = new[]
        {
            new SafetyCheckItem { PropertyId = propertyId, Category = "PCCC", Title = "Bình chữa cháy xách tay (bột ABC / CO2)", Requirement = "Tối thiểu 1 bình/tầng, còn áp suất xanh, kiểm định định kỳ 6 tháng", IsCompliant = true, NextDueDate = new DateTime(2027, 3, 15) },
            new SafetyCheckItem { PropertyId = propertyId, Category = "PCCC", Title = "Lối thoát nạn thứ 2 & cửa mở chuồng cọp", Requirement = "Ban công / sân thượng có lối thoát, không khoá chết, có thang dây hoặc búa phá kính", IsCompliant = true, NextDueDate = new DateTime(2027, 6, 1) },
            new SafetyCheckItem { PropertyId = propertyId, Category = "PCCC", Title = "Đèn chiếu sáng sự cố & biển chỉ dẫn EXIT", Requirement = "Lắp tại hành lang và cầu thang bộ, hoạt động khi mất điện", IsCompliant = true, NextDueDate = new DateTime(2027, 6, 1) },
            new SafetyCheckItem { PropertyId = propertyId, Category = "PCCC", Title = "Cửa ngăn cháy / vách ngăn khu để xe tầng 1", Requirement = "Tách biệt khu vực để xe máy, xe điện với cầu thang bộ lên tầng ở", IsCompliant = false, Note = "Cần lắp thêm cửa chống cháy cầu thang" },
            new SafetyCheckItem { PropertyId = propertyId, Category = "Điện/Xe điện", Title = "Khu vực sạc xe máy điện / xe đạp điện an toàn", Requirement = "Có aptomat chống giật/chống quá tải riêng, không sạc qua đêm sau 23h", IsCompliant = false, Note = "Cần gắn ổ cắm hẹn giờ ngắt điện" },
            new SafetyCheckItem { PropertyId = propertyId, Category = "PCCC", Title = "Bảng Nội quy PCCC, Tiêu lệnh chữa cháy & Sơ đồ thoát nạn", Requirement = "Niêm yết rõ ràng ở khu vực cổng và hành lang các tầng", IsCompliant = true },
            new SafetyCheckItem { PropertyId = propertyId, Category = "ANTT", Title = "Camera an ninh cổng ra vào & bãi để xe", Requirement = "Lưu trữ tối thiểu 15–30 ngày, góc quay rõ biển số xe và người ra vào", IsCompliant = true },
            new SafetyCheckItem { PropertyId = propertyId, Category = "ANTT", Title = "Khai báo lưu trú / tạm trú trên VNeID (ASM)", Requirement = "100% khách thuê & người ở chung được khai báo đúng thời hạn Luật Cư trú 2020", IsCompliant = false, Note = "Còn khách chưa khai báo tạm trú" },
        };
        db.SafetyChecks.AddRange(items);
        db.SaveChanges();
    }

    private static void MigratePlainTextPasswords(AppDbContext db)
    {
        var unhashed = db.StaffMembers
            .ToList()
            .Where(s => !PasswordHasher.IsHashed(s.Password))
            .ToList();

        if (unhashed.Count == 0) return;

        // Sao lưu an toàn trước khi nâng cấp mật khẩu trên CSDL đang tồn tại
        if (File.Exists(AppDbContext.DbPath))
            AutoBackupService.RunBackupNow(out _, out _, label: "PrePasswordHash");

        foreach (var member in unhashed)
        {
            string raw = string.IsNullOrEmpty(member.Password) ? "12345678" : member.Password;
            member.Password = PasswordHasher.HashPassword(raw);
        }
        db.SaveChanges();
    }
}

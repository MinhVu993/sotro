using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace UniStayDesktop.Models;

public class Property
{
    public int Id { get; set; }
    [Required] public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = "NT";
    public string Address { get; set; } = string.Empty;
    public decimal ElectricUnitPrice { get; set; } = 4000;
    public string ElectricPricingMode { get; set; } = "Đơn giá cố định";
    public string WaterPricingMode { get; set; } = "Khoán theo người"; // Khoán theo người | Theo đồng hồ (m³)
    public decimal WaterUnitPrice { get; set; } = 100000; // per person
    public decimal WaterPricePerM3 { get; set; } = 18000; // per m³
    public decimal WifiFee { get; set; } = 100000;
    public decimal TrashFee { get; set; } = 30000;
    public decimal ParkingFeePerVehicle { get; set; } = 100000;
    public string BankName { get; set; } = "Vietcombank";
    public string BankAccountNumber { get; set; } = "1029384756";
    public string BankAccountHolder { get; set; } = "NGUYEN VAN CHU";

    // Cấu hình bảng giá Nhà nghỉ / Thuê ngắn hạn (Giờ - Qua đêm - Ngày)
    public int FirstHoursCount { get; set; } = 2;            // Số giờ đầu (VD: 2 giờ đầu)
    public decimal FirstHoursPrice { get; set; } = 80000;    // Giá giờ đầu (VD: 80,000đ)
    public decimal ExtraHourPrice { get; set; } = 20000;     // Giá mỗi giờ tiếp theo (VD: 20,000đ)
    public decimal OvernightPrice { get; set; } = 180000;    // Giá qua đêm (22h -> 12h hôm sau)
    public decimal DailyPrice { get; set; } = 250000;        // Giá theo ngày (24h)
    public int RoundingMinutes { get; set; } = 15;           // Quá X phút làm tròn thêm 1 giờ

    public List<Room> Rooms { get; set; } = new();
}

public enum RoomStatus
{
    Vacant = 0,      // Trống
    Occupied = 1,    // Đã thuê
    Maintenance = 2, // Bảo trì
    Cleaning = 3     // Đang dọn
}

public class Room
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public Property? Property { get; set; }

    [Required] public string Name { get; set; } = string.Empty;
    public string Zone { get; set; } = "Khu A"; // Khu / Dãy (VD: Khu A, Khu B, Dãy trệt...)
    public int Floor { get; set; } = 1;
    public decimal MonthlyRent { get; set; } = 3000000;
    public decimal Deposit { get; set; } = 3000000;
    public double AreaSqm { get; set; } = 20;
    public int MaxOccupants { get; set; } = 2;
    public string Amenities { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public RoomStatus Status { get; set; } = RoomStatus.Vacant;

    public string StatusLabel => Status switch
    {
        RoomStatus.Occupied => "Đã thuê",
        RoomStatus.Maintenance => "Bảo trì",
        RoomStatus.Cleaning => "Đang dọn",
        _ => "Trống"
    };
}

public class Tenant
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public int? RoomId { get; set; }
    public Room? Room { get; set; }

    [Required] public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public DateTime? DateOfBirth { get; set; }
    public string Gender { get; set; } = string.Empty;
    public string IdCardNumber { get; set; } = string.Empty;
    public string OldIdCardNumber { get; set; } = string.Empty;
    public DateTime? IdCardIssueDate { get; set; }
    public string PermanentAddress { get; set; } = string.Empty;
    public string LicensePlates { get; set; } = string.Empty;     // VD: 59X1-123.45, 59G2-888.99
    public string EmergencyContact { get; set; } = string.Empty;  // SĐT người thân khẩn cấp
    public int OccupantsCount { get; set; } = 1;
    public int VehiclesCount { get; set; } = 1;
    public DateTime MoveInDate { get; set; } = DateTime.Today;
    public bool TemporaryResidenceRegistered { get; set; } = false;
    public DateTime? TempResidenceExpiry { get; set; }
    public bool HasActiveContract { get; set; } = false;
    public string Status { get; set; } = "Đang ở"; // Đang ở, Sắp chuyển đi, Đã chuyển đi
    public bool IsDeleted { get; set; } = false;
}

public class Roommate
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    [Required] public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public DateTime? DateOfBirth { get; set; }
    public string Gender { get; set; } = string.Empty;
    public string IdCardNumber { get; set; } = string.Empty;
    public string OldIdCardNumber { get; set; } = string.Empty;
    public DateTime? IdCardIssueDate { get; set; }
    public string PermanentAddress { get; set; } = string.Empty;
    public string Relationship { get; set; } = "Bạn cùng phòng";
    public bool TemporaryResidenceRegistered { get; set; } = false;
    public DateTime? TempResidenceExpiry { get; set; }
}

public class SafetyCheckItem
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public string Category { get; set; } = "PCCC"; // PCCC, ANTT, Điện/Xe điện
    public string Title { get; set; } = string.Empty;
    public string Requirement { get; set; } = string.Empty;
    public bool IsCompliant { get; set; }
    public DateTime? NextDueDate { get; set; }
    public string Note { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class MeterReading
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public int RoomId { get; set; }
    public Room? Room { get; set; }

    public string Period { get; set; } = "12/2026";
    public string MeterType { get; set; } = "Electric"; // Electric | Water
    public int PreviousReading { get; set; }
    public int CurrentReading { get; set; }
    public int Consumption => Math.Max(0, CurrentReading - PreviousReading);
    public DateTime RecordedAt { get; set; } = DateTime.Now;
    public string Status { get; set; } = "Đã lưu";
    public string WarningNote { get; set; } = string.Empty;
    public string ImagePath { get; set; } = string.Empty;
}

public enum InvoiceStatus
{
    Unpaid = 0,   // Chưa thu
    Partial = 1,  // Thu một phần
    Paid = 2      // Đã thu
}

public class Invoice
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public int RoomId { get; set; }
    public Room? Room { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public string Period { get; set; } = "12/2026";

    public decimal RoomRent { get; set; }
    public int ElectricKwh { get; set; }
    public decimal ElectricAmount { get; set; }
    public decimal OtherFees { get; set; }
    public decimal TotalAmount => RoomRent + ElectricAmount + OtherFees;
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount => Math.Max(0, TotalAmount - PaidAmount);

    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(5);
    public bool SentToTenant { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Unpaid;
    public string Note { get; set; } = string.Empty;

    public string StatusLabel => Status switch
    {
        InvoiceStatus.Paid => "Đã thu",
        InvoiceStatus.Partial => "Thu một phần",
        _ => "Chưa thu"
    };
}

public class Contract
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string RoomName { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime EndDate { get; set; } = DateTime.Today.AddMonths(12);
    public decimal MonthlyRent { get; set; }
    public bool LandlordSigned { get; set; } = true;
    public bool TenantOtpSigned { get; set; } = true;
    public string Status { get; set; } = "Hiệu lực";
}

public class StaffMember
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Password { get; set; } = "12345678";
    public string Role { get; set; } = "Quản lý"; // Quản lý, Kế toán, Vận hành
    public string AssignedProperties { get; set; } = "Tất cả cơ sở";
    public bool IsActive { get; set; } = true;
    public DateTime LastLogin { get; set; } = DateTime.Now;
}

public class Expense
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public string Period { get; set; } = "12/2026";
    public DateTime Date { get; set; } = DateTime.Today;
    public string Category { get; set; } = "Điện EVN"; // Điện EVN, Nước tổng, Sửa chữa, Lương NV, Khác
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Note { get; set; } = string.Empty;
}

public class MaintenanceTicket
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public string RoomName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public decimal Cost { get; set; }
    public string PaidBy { get; set; } = "Chủ nhà"; // Chủ nhà | Khách thuê
    public string Status { get; set; } = "Đang xử lý"; // Đang xử lý | Hoàn thành
    public DateTime CreatedAt { get; set; } = DateTime.Today;
}

public class RoomBooking
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public string RoomName { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public decimal DepositAmount { get; set; } = 1000000;
    public DateTime ExpectedMoveIn { get; set; } = DateTime.Today.AddDays(7);
    public string Status { get; set; } = "Đang giữ chỗ"; // Đang giữ chỗ | Đã nhận phòng | Huỷ cọc
    public string Note { get; set; } = string.Empty;
}

public class PriceHistory
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public string ItemName { get; set; } = string.Empty; // Giá điện, Giá nước, Phí Wifi, Phí rác, Phí gửi xe
    public string OldValue { get; set; } = string.Empty;
    public string NewValue { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; } = DateTime.Now;
    public string Note { get; set; } = string.Empty;
}

public class HourlyStay
{
    public int Id { get; set; }
    public int PropertyId { get; set; }
    public int RoomId { get; set; }
    public Room? Room { get; set; }

    public string GuestName { get; set; } = string.Empty;
    public string IdCardNumber { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string StayType { get; set; } = "Theo giờ"; // Theo giờ | Qua đêm | Theo ngày

    public DateTime CheckInTime { get; set; } = DateTime.Now;
    public DateTime? CheckOutTime { get; set; }

    public decimal RoomCharge { get; set; }
    public decimal ServiceCharge { get; set; }
    public string ServicesSummary { get; set; } = string.Empty;
    public decimal TotalAmount => RoomCharge + ServiceCharge;
    public decimal PaidAmount { get; set; }

    public string Status { get; set; } = "Đang ở"; // Đang ở | Đã trả phòng
    public string Note { get; set; } = string.Empty;

    public decimal EstimateRoomCharge(Property p, DateTime atTime)
    {
        var elapsed = atTime - CheckInTime;
        if (elapsed.TotalMinutes < 0) elapsed = TimeSpan.Zero;

        if (StayType == "Qua đêm")
        {
            return p.OvernightPrice;
        }
        if (StayType == "Theo ngày")
        {
            int days = Math.Max(1, (int)Math.Ceiling(elapsed.TotalHours / 24.0));
            return days * p.DailyPrice;
        }

        // Theo giờ: giờ đầu + giờ phụ trội với quy tắc làm tròn phút
        int firstHrs = Math.Max(1, p.FirstHoursCount);
        double totalMins = elapsed.TotalMinutes;
        int wholeHours = (int)(totalMins / 60);
        double remMins = totalMins % 60;
        int billedHours = wholeHours + (remMins > p.RoundingMinutes ? 1 : 0);
        if (billedHours <= firstHrs) return p.FirstHoursPrice;
        return p.FirstHoursPrice + (billedHours - firstHrs) * p.ExtraHourPrice;
    }
}

using System.ComponentModel.DataAnnotations;

namespace SmartParking.Application.DTOs.Sessions;

public sealed class ConfirmSensorOccupiedSlotRequestDto
{
    public string PlateNumber { get; set; } = string.Empty;
}

public class ParkingSessionDto
{
    public long Id { get; set; }
    public int LotId { get; set; }
    public string LotName { get; set; } = string.Empty;
    public long? VehicleId { get; set; }
    public long? BookingId { get; set; }
    public string? BookingStatus { get; set; }
    public string? TicketCode { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhoneNumber { get; set; }
    public string? CustomerEmail { get; set; }
    public string? VehicleBrand { get; set; }
    public string? VehicleModel { get; set; }
    public string? VehicleColor { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string VerificationStatus { get; set; } = "LEGACY";
    public int? ZoneId { get; set; }
    public long? PolicyId { get; set; }
    public long Revision { get; set; }
    public DateTime CheckInTime { get; set; }
    public DateTime? CheckOutTime { get; set; }
    public long? CurrentSlotId { get; set; }
    public string? SlotCode { get; set; }
    public string? SlotPhysicalStatus { get; set; }
    public int? FloorNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool IsMonthlyPass { get; set; }
    public decimal TotalFee { get; set; }
    public DateTime? PaidAt { get; set; }
    public long? EntryImageId { get; set; }
    public string? CheckInImageUrl { get; set; }
    public string? CheckOutImageUrl { get; set; }
    public double? DurationMinutes { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CheckInRequestDto
{
    [Required(ErrorMessage = "Bãi đỗ xe không được để trống.")]
    [Range(1, int.MaxValue, ErrorMessage = "ID bãi đỗ xe không hợp lệ.")]
    public int LotId { get; set; }

    [Required(ErrorMessage = "Biển số xe không được để trống.")]
    [RegularExpression(@"^\d{2}[A-Za-z][ -]?\d{3}\.?\d{2}$", ErrorMessage = "Biển số ô tô không đúng định dạng. Ví dụ hợp lệ: 51F-123.45.")]
    public string PlateNumber { get; set; } = string.Empty;

    public long? SlotId { get; set; }

    [MaxLength(500, ErrorMessage = "URL hình ảnh check-in không được vượt quá 500 ký tự.")]
    public string? CheckInImageUrl { get; set; }

    public long? EntryRecognitionId { get; set; }
}

public class ConfirmBookingParkedRequestDto
{
    [Required(ErrorMessage = "Biển số xe không được để trống.")]
    [RegularExpression(@"^\d{2}[A-Za-z][ -]?\d{3}\.?\d{2}$", ErrorMessage = "Biển số ô tô không đúng định dạng. Ví dụ hợp lệ: 51F-123.45.")]
    public string PlateNumber { get; set; } = string.Empty;

    [Range(1, long.MaxValue, ErrorMessage = "ID ô đỗ không hợp lệ.")]
    public long SlotId { get; set; }

    [Required(ErrorMessage = "Ảnh biển số xe là bắt buộc.")]
    [MaxLength(500, ErrorMessage = "URL hình ảnh không được vượt quá 500 ký tự.")]
    public string CheckInImageUrl { get; set; } = string.Empty;
}

public class CheckInBookingRequestDto
{
    [Required(ErrorMessage = "Biển số xe không được để trống.")]
    [RegularExpression(@"^\d{2}[A-Za-z][ -]?\d{3}\.?\d{2}$", ErrorMessage = "Biển số ô tô không đúng định dạng. Ví dụ hợp lệ: 51F-123.45.")]
    public string PlateNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ảnh biển số xe là bắt buộc.")]
    [MaxLength(500, ErrorMessage = "URL hình ảnh không được vượt quá 500 ký tự.")]
    public string CheckInImageUrl { get; set; } = string.Empty;
}

public class AssignBookingSlotRequestDto
{
    [Range(1, long.MaxValue, ErrorMessage = "ID ô đỗ không hợp lệ.")]
    public long SlotId { get; set; }

    [MaxLength(255, ErrorMessage = "Ghi chú không được vượt quá 255 ký tự.")]
    public string? Notes { get; set; }
}

public class CheckOutRequestDto
{
    [MaxLength(40)]
    public string? TicketCode { get; set; }
    [MaxLength(500, ErrorMessage = "URL hình ảnh check-out không được vượt quá 500 ký tự.")]
    public string? CheckOutImageUrl { get; set; }

    [MaxLength(20, ErrorMessage = "Biển số xe xác nhận xuất bãi không được vượt quá 20 ký tự.")]
    public string? ConfirmedPlateNumber { get; set; }

    public long? ExitRecognitionId { get; set; }

    public bool? AllowExitWithoutPayment { get; set; }

    [MaxLength(500, ErrorMessage = "Lý do miễn trừ thanh toán không được vượt quá 500 ký tự.")]
    public string? ExemptionReason { get; set; }
}

public class PaymentClearanceRequestDto
{
    [Required(ErrorMessage = "Số tiền thanh toán là bắt buộc.")]
    [Range(0, 100_000_000, ErrorMessage = "Số tiền thanh toán không hợp lệ (phải từ 0 đến 100,000,000 VNĐ).")]
    public decimal AmountPaid { get; set; }

    [Required(ErrorMessage = "Mã tham chiếu giao dịch (TransactionRef) là bắt buộc.")]
    [MaxLength(100, ErrorMessage = "Mã tham chiếu giao dịch không được vượt quá 100 ký tự.")]
    public string TransactionRef { get; set; } = string.Empty;

    [MaxLength(50, ErrorMessage = "Phương thức thanh toán không được vượt quá 50 ký tự.")]
    public string? PaymentMethod { get; set; }
}

public class ParkingSessionFilterDto
{
    public int? LotId { get; set; }
    public string? PlateNumber { get; set; }
    public string? Status { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class VerifySessionSlotRequestDto
{
    [Required(ErrorMessage = "Vị trí đỗ xe không được để trống.")]
    [Range(1, long.MaxValue, ErrorMessage = "ID vị trí đỗ xe không hợp lệ.")]
    public long SlotId { get; set; }

    [MaxLength(500, ErrorMessage = "Ghi chú không được vượt quá 500 ký tự.")]
    public string? Notes { get; set; }
}

public class ReportWrongSlotSessionRequestDto
{
    [Required(ErrorMessage = "Vị trí đỗ xe thực tế không được để trống.")]
    [Range(1, long.MaxValue, ErrorMessage = "ID vị trí đỗ xe thực tế không hợp lệ.")]
    public long ActualSlotId { get; set; }

    [MaxLength(500, ErrorMessage = "Lý do/ghi chú không được vượt quá 500 ký tự.")]
    public string? Reason { get; set; }
}

public class UnmatchedSessionDto
{
    public long SessionId { get; set; }
    public int LotId { get; set; }
    public string LotName { get; set; } = string.Empty;
    public string PlateNumber { get; set; } = string.Empty;
    public DateTime CheckInTime { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? CheckInImageUrl { get; set; }
    public long? BookingId { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhoneNumber { get; set; }
}

public class UnmatchedSlotDto
{
    public long SlotId { get; set; }
    public int LotId { get; set; }
    public string LotName { get; set; } = string.Empty;
    public string SlotCode { get; set; } = string.Empty;
    public int FloorNumber { get; set; }
    public string PhysicalStatus { get; set; } = string.Empty;
    public DateTime? LastStatusChangedAt { get; set; }
}

/// <summary>
/// Hợp đồng Core → Payment: dữ kiện để Payment tự tính phí phía server. Thời gian theo UTC.
/// BillingStart/End chưa được nhóm chốt nên Core trả dữ kiện gốc (giờ vào, giờ xác minh) thay vì một mốc tự suy diễn.
/// </summary>
public sealed record PaymentBillingContextDto(
    long SessionId,
    int LotId,
    int? ZoneId,
    long? PolicyId,
    long? BookingId,
    string PlateNumber,
    string Status,
    string VerificationStatus,
    bool Ticketed,
    DateTime EnteredAt,
    DateTime? VerifiedAt,
    DateTime? CheckedOutAt,
    decimal TotalFee,
    DateTime? PaidAt,
    DateTime GeneratedAt);

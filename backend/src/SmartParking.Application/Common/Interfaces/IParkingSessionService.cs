using SmartParking.Application.Common.Models;
using SmartParking.Application.DTOs.Sessions;

namespace SmartParking.Application.Common.Interfaces;

public interface IParkingSessionService
{
    Task<(bool Success, string Message, CounterFeeQuote? Data)> QuoteCounterFeeAsync(
        long sessionId, long? actorId, string actorRole, CancellationToken ct = default);
    Task<(bool Success, string Message, CounterQrPayment? Data)> CreateCounterQrAsync(
        long sessionId, long? actorId, string actorRole, CancellationToken ct = default);
    Task<(bool Success, string Message, CounterQrPayment? Data)> CheckCounterQrAsync(
        long sessionId, long? actorId, string actorRole, CancellationToken ct = default);
    Task<(bool Success, string Message, CounterPaymentReceipt? Data)> RecordCounterPaymentAsync(
        long sessionId, long? actorId, string actorRole, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> CheckInAsync(CheckInRequestDto request, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> ConfirmBookingParkedAsync(long bookingId, ConfirmBookingParkedRequestDto request, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> CheckInBookingAtGateAsync(long bookingId, CheckInBookingRequestDto request, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> AssignBookingSlotAsync(long sessionId, AssignBookingSlotRequestDto request, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> CheckOutAsync(long sessionId, CheckOutRequestDto request, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<PagedResult<ParkingSessionDto>> GetActiveSessionsAsync(ParkingSessionFilterDto filter, long? currentUserId, string currentUserRole, CancellationToken ct = default);
    Task<PagedResult<ParkingSessionDto>> GetUserSessionsAsync(long userId, ParkingSessionFilterDto filter, CancellationToken ct = default);
    Task<ParkingSessionDto?> GetSessionByIdAsync(long id, long? currentUserId, string currentUserRole, CancellationToken ct = default);
    Task<ParkingSessionDto?> GetActiveSessionByPlateAsync(string plateNumber, long? currentUserId, string currentUserRole, CancellationToken ct = default);
    Task<IReadOnlyList<UnmatchedSessionDto>> GetUnmatchedSessionsAsync(int lotId, long? actorId, string actorRole, CancellationToken ct = default);
    Task<IReadOnlyList<UnmatchedSlotDto>> GetUnmatchedOccupiedSlotsAsync(int lotId, long? actorId, string actorRole, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> ConfirmSensorOccupiedSlotAsync(long slotId, string plateNumber, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> VerifySessionSlotAsync(long sessionId, VerifySessionSlotRequestDto request, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> ReportSessionWrongSlotAsync(long sessionId, ReportWrongSlotSessionRequestDto request, long? actorId, string actorRole, string? ipAddress, CancellationToken ct = default);
    Task<MonthlyTrafficStatsDto> GetMonthlyTrafficStatsAsync(int year, int month, int? lotId, IReadOnlyList<int>? allowedLotIds = null, CancellationToken ct = default);
    /// <summary>Dữ kiện tính phí (chỉ đọc) cho Payment Service; Core không tự tính giá.</summary>
    Task<PaymentBillingContextDto?> GetPaymentBillingContextAsync(long sessionId, CancellationToken ct = default);
    Task<(bool Success, string Message, ParkingSessionDto? Data)> RecordPaymentClearanceAsync(long sessionId, decimal amountPaid, string transactionRef, string? paymentMethod, long? actorId, string actorRole, string? ipAddress, bool isTrustedPaymentServerFlow = false, CancellationToken ct = default, decimal? totalFee = null);
}

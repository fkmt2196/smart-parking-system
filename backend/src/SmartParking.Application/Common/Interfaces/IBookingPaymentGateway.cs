namespace SmartParking.Application.Common.Interfaces;

public sealed record BookingPaymentLink(string PaymentUrl, string InvoiceId);
public sealed record CounterPaymentReceipt(string InvoiceId, string TransactionRef, decimal TotalFee, decimal AmountPaid);

/// <summary>QR chuyển khoản tại cổng ra. Status: NONE, PENDING, PAID, CANCELLED.</summary>
public sealed record CounterQrPayment(string Status, decimal TotalFee = 0, decimal AmountDue = 0, string? CheckoutUrl = null,
    string? QrCode = null, string? AccountName = null, string? AccountNumber = null, string? Description = null,
    DateTime? ExpiresAtUtc = null);

/// <summary>Phí tạm tính tại cổng ra do Payment Service tính.</summary>
public sealed record CounterFeeQuote(decimal TotalFee, decimal AmountDue, decimal PrepaidAmount, int GraceMinutes);

public interface IBookingPaymentGateway
{
    Task<CounterFeeQuote> GetCounterQuoteAsync(
        long sessionId, long? bookingId, string plateNumber, DateTime checkInTime,
        decimal prepaidAmount, CancellationToken ct = default);

    Task<CounterQrPayment> CreateCounterQrAsync(
        long sessionId, long? bookingId, string plateNumber, DateTime checkInTime,
        decimal prepaidAmount, CancellationToken ct = default);

    Task<CounterQrPayment> GetCounterQrAsync(long sessionId, CancellationToken ct = default);

    Task<BookingPaymentLink> CreateBookingPaymentLinkAsync(
        long bookingId, decimal amount, string plateNumber, DateTime startTime, CancellationToken ct = default);

    Task<CounterPaymentReceipt> RecordCounterPaymentAsync(
        long sessionId, long? bookingId, string plateNumber, DateTime checkInTime,
        decimal prepaidAmount, CancellationToken ct = default);
}

/// <summary>Lỗi từ Payment Service có thông điệp an toàn để hiển thị cho nhân viên.</summary>
public sealed class PaymentGatewayException(string message) : InvalidOperationException(message);

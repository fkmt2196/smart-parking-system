namespace SmartParking.Application.Common.Interfaces;

public sealed record BookingPaymentLink(string PaymentUrl, string InvoiceId);
public sealed record CounterPaymentReceipt(string InvoiceId, string TransactionRef, decimal TotalFee, decimal AmountPaid);

public interface IBookingPaymentGateway
{
    Task<BookingPaymentLink> CreateBookingPaymentLinkAsync(
        long bookingId, decimal amount, string plateNumber, DateTime startTime, CancellationToken ct = default);

    Task<CounterPaymentReceipt> RecordCounterPaymentAsync(
        long sessionId, long? bookingId, string plateNumber, DateTime checkInTime,
        decimal prepaidAmount, CancellationToken ct = default);
}

/// <summary>Lỗi từ Payment Service có thông điệp an toàn để hiển thị cho nhân viên.</summary>
public sealed class PaymentGatewayException(string message) : InvalidOperationException(message);

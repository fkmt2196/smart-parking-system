using Domain.Entities;

namespace Application.Interfaces.PayOS;

public sealed record CounterQrLink(string CheckoutUrl, string QrCode, string AccountName, string AccountNumber, string Description);

/// <summary>Trạng thái link PayOS, viết hoa: PENDING, PROCESSING, UNDERPAID, PAID, CANCELLED, EXPIRED, FAILED.</summary>
public sealed record CounterQrState(string Status, long AmountPaid);

public interface ICounterQrProvider
{
    bool IsConfigured { get; }
    Task<CounterQrLink> CreateCounterLinkAsync(long orderCode, int amount, string description, long expiresAtUnixSeconds, CancellationToken ct);
    Task<CounterQrState> GetCounterLinkAsync(long orderCode, CancellationToken ct);
    Task CancelCounterLinkAsync(long orderCode, CancellationToken ct);
}

public interface ICounterInvoiceStore
{
    /// <summary>Hóa đơn thu tại quầy (tiền mặt và QR) của một phiên, kèm giao dịch.</summary>
    Task<IReadOnlyList<Invoice>> FindBySessionAsync(long coreSessionId, CancellationToken ct);
    Task<long?> FindSessionByTransactionAsync(string transactionNo, CancellationToken ct);
    void Add(Invoice invoice);
    Task SaveAsync(CancellationToken ct);
}

public interface ICoreClearanceClient
{
    Task<bool> ClearSessionAsync(long sessionId, decimal amount, decimal totalFee, string transactionRef,
        string paymentMethod, DateTime paidAtUtc, CancellationToken ct);
}

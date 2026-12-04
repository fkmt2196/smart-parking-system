using System.Collections.Concurrent;
using Application.Interfaces;
using Application.Interfaces.PayOS;
using Domain.Constants;
using Domain.Entities;
using Microsoft.Extensions.Logging;

namespace Application.Services.PayOS;

public sealed record CounterQrRequest(long SessionId, long? BookingId, string PlateNumber, DateTime CheckInTime, decimal PrepaidAmount);

/// <summary>Status: NONE, PENDING, PAID, CANCELLED.</summary>
public sealed record CounterQrResult(string Status, decimal TotalFee = 0, decimal AmountDue = 0, string? CheckoutUrl = null,
    string? QrCode = null, string? AccountName = null, string? AccountNumber = null, string? Description = null,
    DateTime? ExpiresAtUtc = null);

/// <summary>Phí tạm tính để nhân viên xem trước khi thu; không ghi gì vào database.</summary>
public sealed record CounterFeeQuote(decimal TotalFee, decimal AmountDue, decimal PrepaidAmount, int GraceMinutes);

public sealed class CounterQrException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>Khóa theo phiên để tạo QR, kiểm tra QR và thu tiền mặt không chạy chồng nhau (Payment chạy một instance).</summary>
public static class CounterSessionLock
{
    private static readonly ConcurrentDictionary<long, SemaphoreSlim> Gates = new();

    public static async Task<IDisposable> AcquireAsync(long sessionId, CancellationToken ct)
    {
        var gate = Gates.GetOrAdd(sessionId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        return new Release(gate);
    }

    private sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }
}

/// <summary>Thu phí xe ra bằng QR chuyển khoản PayOS. Chỉ đánh dấu hóa đơn đã trả sau khi PayOS báo đủ tiền và Core xác nhận.</summary>
public sealed class CounterQrPaymentService(
    ICounterInvoiceStore invoices,
    ICounterQrProvider payOS,
    ICoreClearanceClient core,
    IBillingEngine billing,
    ILogger<CounterQrPaymentService> logger)
{
    public const string QrPurpose = "COUNTER_QR";
    public const string CashPurpose = "COUNTER_CHECKOUT";
    private const string Method = "PAYOS";
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);

    public async Task<CounterQrResult> CreateAsync(CounterQrRequest request, CancellationToken ct)
    {
        using var gate = await CounterSessionLock.AcquireAsync(request.SessionId, ct);
        if (!payOS.IsConfigured) throw new CounterQrException(503, "PayOS chưa được cấu hình trên Payment Service.");

        var existing = await invoices.FindBySessionAsync(request.SessionId, ct);
        if (existing.Any(i => i.Purpose == CashPurpose))
            throw new CounterQrException(409, "Phiên đã có biên nhận tiền mặt. Bấm Thu tiền tại quầy để xác nhận lại.");
        var settled = await CloseOpenLinksAsync(existing, ct);
        if (settled is not null) return settled;

        var now = DateTime.UtcNow;
        var totalFee = CurrentFee(request, now);
        var amountDue = Math.Max(0m, totalFee - request.PrepaidAmount);
        if (amountDue <= 0 || amountDue != decimal.Truncate(amountDue) || amountDue > int.MaxValue)
            throw new CounterQrException(400, "Không có số tiền phù hợp để tạo QR. Bấm Thu tiền tại quầy để xác nhận.");

        var orderCode = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 100 + Random.Shared.Next(0, 100);
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(), CoreSessionId = request.SessionId, BookingId = request.BookingId, Purpose = QrPurpose,
            TotalAmount = amountDue, GrossAmount = totalFee, Status = "Pending", CreatedAt = now,
            SessionId = null, Session = null, Transactions = new List<PaymentTransaction>()
        };
        invoice.Transactions.Add(new PaymentTransaction
        {
            Id = Guid.NewGuid(), InvoiceId = invoice.Id, Invoice = invoice, Amount = amountDue, PaymentMethod = Method,
            TransactionNo = Reference(orderCode), ResponseCode = "", Status = "Pending", CreatedAt = now
        });
        // Lưu trước khi gọi PayOS để không bao giờ có link trả tiền mà hệ thống không theo dõi.
        invoices.Add(invoice);
        await invoices.SaveAsync(ct);

        var expiresAt = now.Add(LinkLifetime);
        try
        {
            var link = await payOS.CreateCounterLinkAsync(orderCode, (int)amountDue, $"GUIXE{request.SessionId}",
                new DateTimeOffset(expiresAt).ToUnixTimeSeconds(), ct);
            return new CounterQrResult("PENDING", totalFee, amountDue, link.CheckoutUrl, link.QrCode,
                link.AccountName, link.AccountNumber, link.Description, expiresAt);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "PayOS counter link creation failed for session {SessionId}.", request.SessionId);
            Close(invoice);
            await invoices.SaveAsync(ct);
            throw new CounterQrException(502, "PayOS không tạo được mã QR. Thử lại hoặc thu tiền mặt.");
        }
    }

    public async Task<CounterFeeQuote> QuoteAsync(CounterQrRequest request, CancellationToken ct)
    {
        // Đã có biên nhận tiền mặt thì phí đã chốt; thu lại phải đúng số đó.
        var receipt = (await invoices.FindBySessionAsync(request.SessionId, ct)).FirstOrDefault(i => i.Purpose == CashPurpose);
        var totalFee = receipt is null
            ? CurrentFee(request, DateTime.UtcNow)
            : receipt.GrossAmount ?? receipt.TotalAmount + request.PrepaidAmount;
        var amountDue = receipt?.TotalAmount ?? Math.Max(0m, totalFee - request.PrepaidAmount);
        return new CounterFeeQuote(totalFee, amountDue, request.PrepaidAmount, PricingRules.GracePeriodMinutes);
    }

    private decimal CurrentFee(CounterQrRequest request, DateTime now) =>
        CounterFeeCalculator.Calculate(billing, request.PlateNumber.Trim().ToUpperInvariant(), request.CheckInTime, now);

    public async Task<CounterQrResult> CheckAsync(long sessionId, CancellationToken ct)
    {
        using var gate = await CounterSessionLock.AcquireAsync(sessionId, ct);
        var qr = (await invoices.FindBySessionAsync(sessionId, ct)).Where(i => i.Purpose == QrPurpose).ToList();
        var paid = qr.FirstOrDefault(i => i.Status == "Paid");
        if (paid is not null) return Paid(paid);
        var open = qr.Where(i => i.Status == "Pending").OrderByDescending(i => i.CreatedAt).FirstOrDefault();
        if (open is null) return new CounterQrResult(qr.Count == 0 ? "NONE" : "CANCELLED");

        var state = await QueryAsync(open, ct);
        if (IsFullyPaid(open, state)) return await SettleAsync(open, ct);
        if (state.Status is "CANCELLED" or "EXPIRED" or "FAILED")
        {
            Close(open);
            await invoices.SaveAsync(ct);
            return new CounterQrResult("CANCELLED");
        }
        return new CounterQrResult("PENDING", open.GrossAmount ?? open.TotalAmount, open.TotalAmount);
    }

    /// <summary>Gọi trước khi thu tiền mặt (đang giữ <see cref="CounterSessionLock"/>): hủy QR còn mở để khách không trả hai lần.</summary>
    public async Task ReleaseForCashAsync(long sessionId, CancellationToken ct)
    {
        if (await CloseOpenLinksAsync(await invoices.FindBySessionAsync(sessionId, ct), ct) is not null)
            throw new CounterQrException(409, "Khách đã chuyển khoản cho phiên này. Không thu tiền mặt; hãy kiểm tra lại trạng thái.");
    }

    /// <summary>Webhook đã được xác thực chữ ký ở nơi gọi. Trả false nếu mã đơn không thuộc QR tại quầy.</summary>
    public async Task<bool> HandleVerifiedOrderAsync(long orderCode, CancellationToken ct)
    {
        var sessionId = await invoices.FindSessionByTransactionAsync(Reference(orderCode), ct);
        if (sessionId is null) return false;
        await CheckAsync(sessionId.Value, ct);
        return true;
    }

    private async Task<CounterQrResult?> CloseOpenLinksAsync(IReadOnlyList<Invoice> existing, CancellationToken ct)
    {
        var qr = existing.Where(i => i.Purpose == QrPurpose).ToList();
        var paid = qr.FirstOrDefault(i => i.Status == "Paid");
        if (paid is not null) return Paid(paid);

        foreach (var invoice in qr.Where(i => i.Status == "Pending"))
        {
            var state = await QueryAsync(invoice, ct);
            if (IsFullyPaid(invoice, state)) return await SettleAsync(invoice, ct);
            if (state.Status is "PROCESSING" or "UNDERPAID" || state.AmountPaid > 0)
                throw new CounterQrException(409, "Mã QR trước đang xử lý hoặc khách chuyển thiếu. Kiểm tra giao dịch trên PayOS trước khi thu tiếp.");
            if (state.Status == "PENDING")
            {
                try { await payOS.CancelCounterLinkAsync(OrderCode(invoice), ct); }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Could not cancel counter link for invoice {InvoiceId}.", invoice.Id);
                    throw new CounterQrException(502, "Chưa hủy được mã QR trước. Thử lại sau ít giây.");
                }
            }
            Close(invoice);
            await invoices.SaveAsync(ct);
        }
        return null;
    }

    private async Task<CounterQrState> QueryAsync(Invoice invoice, CancellationToken ct)
    {
        try { return await payOS.GetCounterLinkAsync(OrderCode(invoice), ct); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not read counter link for invoice {InvoiceId}.", invoice.Id);
            throw new CounterQrException(502, "Không hỏi được trạng thái từ PayOS. Thử lại sau ít giây.");
        }
    }

    private async Task<CounterQrResult> SettleAsync(Invoice invoice, CancellationToken ct)
    {
        var transaction = invoice.Transactions.First(t => t.PaymentMethod == Method);
        var paidAt = DateTime.UtcNow;
        var totalFee = invoice.GrossAmount ?? invoice.TotalAmount;
        if (!await core.ClearSessionAsync(invoice.CoreSessionId!.Value, invoice.TotalAmount, totalFee,
                transaction.TransactionNo, Method, paidAt, ct))
            throw new CounterQrException(503, "Đã nhận tiền chuyển khoản nhưng Core chưa xác nhận phiên. Bấm kiểm tra lại, không thu thêm.");
        invoice.Status = "Paid";
        invoice.PaidAt = paidAt;
        transaction.Status = "Success";
        transaction.ResponseCode = "00";
        await invoices.SaveAsync(ct);
        return Paid(invoice);
    }

    private static void Close(Invoice invoice)
    {
        invoice.Status = "Cancelled";
        foreach (var transaction in invoice.Transactions) transaction.Status = "Cancelled";
    }

    private static CounterQrResult Paid(Invoice invoice) =>
        new("PAID", invoice.GrossAmount ?? invoice.TotalAmount, invoice.TotalAmount);

    private static bool IsFullyPaid(Invoice invoice, CounterQrState state) =>
        state.Status == "PAID" && state.AmountPaid >= invoice.TotalAmount;

    private static string Reference(long orderCode) => $"PAYOS-{orderCode}";

    private static long OrderCode(Invoice invoice) =>
        long.Parse(invoice.Transactions.First(t => t.PaymentMethod == Method).TransactionNo["PAYOS-".Length..]);
}

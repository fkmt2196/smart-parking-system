using Application.Interfaces.PayOS;
using Application.Services.PayOS;
using Domain.Entities;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Features.PayOS.Counter;

public sealed class CounterInvoiceStore(PaymentDbContext context) : ICounterInvoiceStore
{
    public async Task<IReadOnlyList<Invoice>> FindBySessionAsync(long coreSessionId, CancellationToken ct) =>
        await context.Invoices.Include(i => i.Transactions)
            .Where(i => i.CoreSessionId == coreSessionId &&
                        (i.Purpose == CounterQrPaymentService.QrPurpose || i.Purpose == CounterQrPaymentService.CashPurpose))
            .ToListAsync(ct);

    public Task<long?> FindSessionByTransactionAsync(string transactionNo, CancellationToken ct) =>
        context.PaymentTransactions
            .Where(t => t.TransactionNo == transactionNo && t.Invoice.Purpose == CounterQrPaymentService.QrPurpose)
            .Select(t => t.Invoice.CoreSessionId)
            .FirstOrDefaultAsync(ct);

    public void Add(Invoice invoice) => context.Invoices.Add(invoice);

    public Task SaveAsync(CancellationToken ct) => context.SaveChangesAsync(ct);
}

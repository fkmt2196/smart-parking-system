using Application.Interfaces;
using Application.Interfaces.PayOS;
using Application.Services.PayOS;
using Domain.Entities;
using Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class CounterQrPaymentServiceTests
{
    private readonly FakeStore store = new();
    private readonly FakePayOS payOS = new();
    private readonly FakeCore core = new();

    private CounterQrPaymentService Service() =>
        new(store, payOS, core, new FixedBilling(), NullLogger<CounterQrPaymentService>.Instance);

    private static CounterQrRequest Request(long sessionId, decimal prepaid = 0) =>
        new(sessionId, null, "37C-375.44", DateTime.UtcNow.AddHours(-2), prepaid);

    [Fact]
    public async Task Create_ChargesFeeMinusDeposit_AndStaysPending()
    {
        var result = await Service().CreateAsync(Request(1001, prepaid: 20000), default);

        Assert.Equal("PENDING", result.Status);
        Assert.Equal(15000m, result.AmountDue);
        Assert.Equal(15000, payOS.CreatedAmount);
        Assert.Equal("Pending", Assert.Single(store.Invoices).Status);
        Assert.Empty(core.Calls);
    }

    [Fact]
    public async Task Quote_ShowsAmountDue_WithoutWriting()
    {
        var quote = await Service().QuoteAsync(Request(1010, prepaid: 50000), default);

        Assert.Equal((35000m, 0m, 50000m), (quote.TotalFee, quote.AmountDue, quote.PrepaidAmount));
        Assert.Empty(store.Invoices);
    }

    [Fact]
    public async Task Quote_AfterCashReceipt_KeepsTheRecordedFee()
    {
        store.Add(new Invoice { Id = Guid.NewGuid(), CoreSessionId = 1011, Purpose = "COUNTER_CHECKOUT", Status = "Paid",
            TotalAmount = 15000, GrossAmount = 15000, Transactions = [] });

        Assert.Equal(15000m, (await Service().QuoteAsync(Request(1011), default)).AmountDue);
    }

    [Fact]
    public async Task Check_PaidInFull_ClearsCoreOnce()
    {
        await Service().CreateAsync(Request(1002), default);
        payOS.State = new CounterQrState("PAID", 35000);

        Assert.Equal("PAID", (await Service().CheckAsync(1002, default)).Status);
        Assert.Equal("PAID", (await Service().CheckAsync(1002, default)).Status);

        Assert.Equal((1002L, 35000m, 35000m, "PAYOS"), Assert.Single(core.Calls));
        Assert.Equal("Paid", store.Invoices[0].Status);
    }

    [Fact]
    public async Task Check_CoreUnavailable_KeepsInvoiceOpenForRetry()
    {
        await Service().CreateAsync(Request(1003), default);
        payOS.State = new CounterQrState("PAID", 35000);
        core.Accept = false;

        var error = await Assert.ThrowsAsync<CounterQrException>(() => Service().CheckAsync(1003, default));

        Assert.Equal(503, error.StatusCode);
        Assert.Equal("Pending", store.Invoices[0].Status);
        core.Accept = true;
        Assert.Equal("PAID", (await Service().CheckAsync(1003, default)).Status);
    }

    [Fact]
    public async Task Check_Underpaid_DoesNotClearCore()
    {
        await Service().CreateAsync(Request(1004), default);
        payOS.State = new CounterQrState("UNDERPAID", 1000);

        Assert.Equal("PENDING", (await Service().CheckAsync(1004, default)).Status);
        await Assert.ThrowsAsync<CounterQrException>(() => Service().ReleaseForCashAsync(1004, default));
        Assert.Empty(core.Calls);
    }

    [Fact]
    public async Task Cash_CancelsOpenQr()
    {
        await Service().CreateAsync(Request(1005), default);

        await Service().ReleaseForCashAsync(1005, default);

        Assert.Equal(1, payOS.Cancelled);
        Assert.Equal("Cancelled", store.Invoices[0].Status);
    }

    [Fact]
    public async Task Cash_AfterCustomerTransferred_IsRefused()
    {
        await Service().CreateAsync(Request(1006), default);
        payOS.State = new CounterQrState("PAID", 35000);

        var error = await Assert.ThrowsAsync<CounterQrException>(() => Service().ReleaseForCashAsync(1006, default));

        Assert.Equal(409, error.StatusCode);
        Assert.Single(core.Calls);
        Assert.Equal(0, payOS.Cancelled);
    }

    [Fact]
    public async Task Cash_WhenQrCannotBeCancelled_IsRefused()
    {
        await Service().CreateAsync(Request(1007), default);
        payOS.FailCancel = true;

        await Assert.ThrowsAsync<CounterQrException>(() => Service().ReleaseForCashAsync(1007, default));
        Assert.Equal("Pending", store.Invoices[0].Status);
    }

    [Fact]
    public async Task Create_Again_ReplacesTheOpenLink()
    {
        await Service().CreateAsync(Request(1008), default);
        await Service().CreateAsync(Request(1008), default);

        Assert.Equal(1, payOS.Cancelled);
        Assert.Single(store.Invoices, i => i.Status == "Pending");
    }

    [Fact]
    public async Task Create_AfterCashReceipt_IsRefused()
    {
        store.Add(new Invoice { Id = Guid.NewGuid(), CoreSessionId = 1009, Purpose = "COUNTER_CHECKOUT", Status = "Paid", Transactions = [] });

        var error = await Assert.ThrowsAsync<CounterQrException>(() => Service().CreateAsync(Request(1009), default));

        Assert.Equal(409, error.StatusCode);
    }

    [Fact]
    public async Task Webhook_ForUnknownOrder_IsNotHandled() =>
        Assert.False(await Service().HandleVerifiedOrderAsync(42, default));

    private sealed class FakeStore : ICounterInvoiceStore
    {
        public List<Invoice> Invoices { get; } = [];
        public Task<IReadOnlyList<Invoice>> FindBySessionAsync(long id, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Invoice>>(Invoices.Where(i => i.CoreSessionId == id).ToList());
        public Task<long?> FindSessionByTransactionAsync(string no, CancellationToken ct) =>
            Task.FromResult(Invoices.FirstOrDefault(i => i.Transactions.Any(t => t.TransactionNo == no))?.CoreSessionId);
        public void Add(Invoice invoice) => Invoices.Add(invoice);
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePayOS : ICounterQrProvider
    {
        public CounterQrState State { get; set; } = new("PENDING", 0);
        public int CreatedAmount { get; private set; }
        public int Cancelled { get; private set; }
        public bool FailCancel { get; set; }
        public bool IsConfigured => true;
        public Task<CounterQrLink> CreateCounterLinkAsync(long orderCode, int amount, string description, long expires, CancellationToken ct)
        {
            CreatedAmount = amount;
            return Task.FromResult(new CounterQrLink("https://pay.test/qr", "qr", "BAI XE", "123", description));
        }
        public Task<CounterQrState> GetCounterLinkAsync(long orderCode, CancellationToken ct) => Task.FromResult(State);
        public Task CancelCounterLinkAsync(long orderCode, CancellationToken ct)
        {
            if (FailCancel) throw new HttpRequestException("down");
            Cancelled++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCore : ICoreClearanceClient
    {
        public bool Accept { get; set; } = true;
        public List<(long, decimal, decimal, string)> Calls { get; } = [];
        public Task<bool> ClearSessionAsync(long sessionId, decimal amount, decimal totalFee, string reference, string method, DateTime paidAt, CancellationToken ct)
        {
            if (Accept) Calls.Add((sessionId, amount, totalFee, method));
            return Task.FromResult(Accept);
        }
    }

    private sealed class FixedBilling : IBillingEngine
    {
        public decimal CalculateFee(ParkingSessionBilling session) => 35000m;
        public decimal CalculateMonthlyFee(VehicleType vehicleType, ParkingZone zone) => 0m;
    }
}

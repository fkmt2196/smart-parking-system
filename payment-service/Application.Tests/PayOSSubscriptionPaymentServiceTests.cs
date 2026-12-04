using Application.Interfaces.PayOS;
using Application.Models.PayOS;
using Application.Services.PayOS;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public sealed class PayOSSubscriptionPaymentServiceTests
{
    [Fact]
    public async Task CreateAsyncChargesExactPackagePriceForSelectedTerm()
    {
        var start = DateTime.UtcNow;
        var prepared = new CorePrepareResponse(
            PaymentIntentId: 1,
            OrderCode: 0,
            OwnerUserId: 7,
            PlanId: 12,
            VehicleId: 34,
            LotId: 5,
            Amount: 2_200_000m,
            Currency: "VND",
            TermMonths: 3,
            BillingPeriodStartUtc: start,
            BillingPeriodEndUtc: start.AddMonths(3),
            ExpiresAtUtc: start.AddHours(24),
            Replay: false);
        var attempts = new FakeAttemptRepository();
        var checkout = new FakeCheckoutProvider();
        var service = new PayOSSubscriptionPaymentService(
            attempts,
            new FakeCoreSubscriptionClient(prepared),
            checkout,
            NullLogger<PayOSSubscriptionPaymentService>.Instance);

        var response = await service.CreateAsync(7, 12, 34, "test-package-3-months", CancellationToken.None);

        var checkoutRequest = Assert.IsType<CreatePayOSLinkRequest>(checkout.Request);
        Assert.Equal(2_200_000, checkoutRequest.Amount);
        Assert.Equal(2_200_000m, response.Amount);
        Assert.Equal(start.AddMonths(3), response.BillingPeriodEndUtc);
        Assert.Equal(start.AddMonths(3), attempts.Attempt!.BillingPeriodEndUtc);
    }

    [Fact]
    public async Task CreateAsyncReusesUnexpiredPendingAttemptForSamePlanAndVehicle()
    {
        var pending = new PayOSPaymentAttempt
        {
            OrderCode = 123456,
            UserId = 7,
            PlanId = 12,
            VehicleId = 34,
            Status = "PENDING",
            CheckoutUrl = "https://payos.example/existing-checkout",
            CreatedAtUtc = DateTime.UtcNow
        };
        var attempts = new FakeAttemptRepository { ReusableAttempt = pending };
        var core = new FakeCoreSubscriptionClient(new CorePrepareResponse(
            1, 0, 7, 12, 34, 5, 2_200_000m, "VND", 3,
            DateTime.UtcNow, DateTime.UtcNow.AddMonths(3), DateTime.UtcNow.AddHours(24), false));
        var checkout = new FakeCheckoutProvider();
        var service = new PayOSSubscriptionPaymentService(
            attempts, core, checkout, NullLogger<PayOSSubscriptionPaymentService>.Instance);

        var response = await service.CreateAsync(7, 12, 34, "new-retry-key", CancellationToken.None);

        Assert.Equal(pending.OrderCode, response.OrderCode);
        Assert.Equal(pending.CheckoutUrl, response.CheckoutUrl);
        Assert.Equal("PENDING", response.Status);
        Assert.True(response.Replay);
        Assert.Equal(0, core.PrepareCalls);
        Assert.Null(checkout.Request);
    }

    [Fact]
    public async Task CreateAsyncDoesNotReuseExpiredPendingAttempt()
    {
        var pending = new PayOSPaymentAttempt
        {
            OrderCode = 123456,
            UserId = 7,
            PlanId = 12,
            VehicleId = 34,
            Status = "PENDING",
            CheckoutUrl = "https://payos.example/expired-checkout",
            CreatedAtUtc = DateTime.UtcNow.AddHours(-25)
        };
        var start = DateTime.UtcNow;
        var attempts = new FakeAttemptRepository { ReusableAttempt = pending };
        var core = new FakeCoreSubscriptionClient(new CorePrepareResponse(
            2, 0, 7, 12, 34, 5, 2_200_000m, "VND", 3,
            start, start.AddMonths(3), start.AddHours(24), false));
        var checkout = new FakeCheckoutProvider();
        var service = new PayOSSubscriptionPaymentService(
            attempts, core, checkout, NullLogger<PayOSSubscriptionPaymentService>.Instance);

        var response = await service.CreateAsync(7, 12, 34, "retry-after-expiry", CancellationToken.None);

        Assert.Equal(1, core.PrepareCalls);
        Assert.NotNull(checkout.Request);
        Assert.NotEqual(pending.OrderCode, response.OrderCode);
    }

    private sealed class FakeAttemptRepository : IPayOSPaymentAttemptRepository
    {
        public PayOSPaymentAttempt? Attempt { get; private set; }
        public PayOSPaymentAttempt? ReusableAttempt { get; init; }

        public Task<PayOSPaymentAttempt?> FindByUserAndIdempotencyKeyAsync(long userId, string idempotencyKey, CancellationToken ct) =>
            Task.FromResult<PayOSPaymentAttempt?>(null);

        public Task<PayOSPaymentAttempt?> FindReusablePendingAsync(
            long userId, long planId, long vehicleId, DateTime createdAfterUtc, CancellationToken ct)
        {
            var candidate = ReusableAttempt;
            return Task.FromResult(candidate is not null && candidate.UserId == userId &&
                candidate.PlanId == planId && candidate.VehicleId == vehicleId && candidate.Status == "PENDING" &&
                !string.IsNullOrWhiteSpace(candidate.CheckoutUrl) && candidate.CreatedAtUtc >= createdAfterUtc
                    ? candidate
                    : null);
        }

        public Task<PayOSPaymentAttempt?> FindByOrderCodeAsync(long orderCode, CancellationToken ct) =>
            Task.FromResult<PayOSPaymentAttempt?>(null);

        public Task<PayOSPaymentAttempt?> FindByIdAsync(long id, CancellationToken ct) =>
            Task.FromResult(Attempt);

        public Task<bool> TryAddAsync(PayOSPaymentAttempt attempt, CancellationToken ct)
        {
            attempt.Id = 1;
            Attempt = attempt;
            return Task.FromResult(true);
        }

        public Task<PayOSPaymentAttempt?> StorePaymentLinkAsync(long id, string paymentLinkId, string checkoutUrl, DateTime updatedAtUtc, CancellationToken ct)
        {
            if (Attempt is null || Attempt.Id != id) return Task.FromResult<PayOSPaymentAttempt?>(null);
            Attempt.PaymentLinkId = paymentLinkId;
            Attempt.CheckoutUrl = checkoutUrl;
            Attempt.UpdatedAtUtc = updatedAtUtc;
            return Task.FromResult<PayOSPaymentAttempt?>(Attempt);
        }

        public Task<bool> TryMarkLinkCreationFailedAsync(long id, DateTime updatedAtUtc, CancellationToken ct) =>
            Task.FromResult(false);

        public Task<IReadOnlyList<PayOSPaymentAttempt>> FindDueCoreConfirmationsAsync(DateTime nowUtc, int limit, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PayOSPaymentAttempt>>(Array.Empty<PayOSPaymentAttempt>());

        public Task SaveAsync(PayOSPaymentAttempt attempt, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeCoreSubscriptionClient(CorePrepareResponse prepared) : ICoreSubscriptionClient
    {
        public int PrepareCalls { get; private set; }

        public Task<CorePrepareResponse> PrepareAsync(long orderCode, long userId, long planId, long vehicleId, CancellationToken ct) =>
            PrepareAsyncCore(orderCode);

        private Task<CorePrepareResponse> PrepareAsyncCore(long orderCode)
        {
            PrepareCalls++;
            return Task.FromResult(prepared with { OrderCode = orderCode });
        }

        public Task<CoreConfirmResponse> ConfirmAsync(long orderCode, decimal amount, string currency, string providerReference, DateTime paidAtUtc, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task CancelAsync(long orderCode, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeCheckoutProvider : IPayOSCheckoutProvider
    {
        public bool IsConfigured => true;
        public CreatePayOSLinkRequest? Request { get; private set; }

        public Task<CreatedPayOSLink> CreatePaymentLinkAsync(CreatePayOSLinkRequest request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(new CreatedPayOSLink("payment-link", "https://payos.example/checkout"));
        }

        public Task<VerifiedPayOSWebhook> VerifyWebhookAsync(string rawBody, CancellationToken ct) =>
            throw new NotImplementedException();
    }
}

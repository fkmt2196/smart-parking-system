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

    private sealed class FakeAttemptRepository : IPayOSPaymentAttemptRepository
    {
        public PayOSPaymentAttempt? Attempt { get; private set; }

        public Task<PayOSPaymentAttempt?> FindByUserAndIdempotencyKeyAsync(long userId, string idempotencyKey, CancellationToken ct) =>
            Task.FromResult<PayOSPaymentAttempt?>(null);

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
        public Task<CorePrepareResponse> PrepareAsync(long orderCode, long userId, long planId, long vehicleId, CancellationToken ct) =>
            Task.FromResult(prepared with { OrderCode = orderCode });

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

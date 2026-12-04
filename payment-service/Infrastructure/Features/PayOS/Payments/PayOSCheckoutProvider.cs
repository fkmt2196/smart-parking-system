using Application.Interfaces.PayOS;
using Application.Models.PayOS;
using Infrastructure.Features.PayOS.Configurations;
using Microsoft.Extensions.Options;
using PayOS.Models.V2.PaymentRequests;
using PayOSClient = PayOS.PayOSClient;

namespace Infrastructure.Features.PayOS.Payments;

public sealed class PayOSCheckoutProvider(IOptions<PayOSOptions> configured) : IPayOSCheckoutProvider, ICounterQrProvider
{
    private readonly PayOSOptions options = configured.Value;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.ClientId) &&
        !string.IsNullOrWhiteSpace(options.ApiKey) && !string.IsNullOrWhiteSpace(options.ChecksumKey) &&
        !string.IsNullOrWhiteSpace(options.ReturnUrl) && !string.IsNullOrWhiteSpace(options.CancelUrl);

    public async Task<CreatedPayOSLink> CreatePaymentLinkAsync(CreatePayOSLinkRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var client = CreateClient();
        var response = await client.PaymentRequests.CreateAsync(new CreatePaymentLinkRequest
        {
            OrderCode = request.OrderCode,
            Amount = request.Amount,
            Description = request.Description,
            ReturnUrl = options.ReturnUrl,
            CancelUrl = options.CancelUrl,
            ExpiredAt = request.ExpiredAtUnixSeconds
        });
        ct.ThrowIfCancellationRequested();
        return new CreatedPayOSLink(response.PaymentLinkId, response.CheckoutUrl);
    }

    public async Task<VerifiedPayOSWebhook> VerifyWebhookAsync(string rawBody, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var webhook = await CreateClient().Webhooks.VerifyAsync(rawBody);
        ct.ThrowIfCancellationRequested();
        return new VerifiedPayOSWebhook(webhook.OrderCode, webhook.Amount, webhook.Code, webhook.Reference,
            webhook.PaymentLinkId, webhook.TransactionDateTime);
    }

    public async Task<CounterQrLink> CreateCounterLinkAsync(long orderCode, int amount, string description,
        long expiresAtUnixSeconds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var response = await CreateClient().PaymentRequests.CreateAsync(new CreatePaymentLinkRequest
        {
            OrderCode = orderCode,
            Amount = amount,
            Description = description,
            ReturnUrl = ForCounter(options.ReturnUrl),
            CancelUrl = ForCounter(options.CancelUrl),
            ExpiredAt = (int)expiresAtUnixSeconds
        });
        return new CounterQrLink(response.CheckoutUrl, response.QrCode, response.AccountName,
            response.AccountNumber, response.Description);
    }

    public async Task<CounterQrState> GetCounterLinkAsync(long orderCode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var link = await CreateClient().PaymentRequests.GetAsync(orderCode);
        return new CounterQrState(link.Status.ToString().ToUpperInvariant(), link.AmountPaid);
    }

    public async Task CancelCounterLinkAsync(long orderCode, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await CreateClient().PaymentRequests.CancelAsync(orderCode, "Thay bằng cách thu khác tại quầy");
    }

    // Trang kết quả dùng tham số này để không tra QR tại quầy như một đơn vé tháng.
    private static string ForCounter(string url) => url + (url.Contains('?') ? "&" : "?") + "counter=1";

    private PayOSClient CreateClient()
    {
        if (!IsConfigured)
            throw new InvalidOperationException("PayOS credentials are not configured.");
        return new PayOSClient(options.ClientId, options.ApiKey, options.ChecksumKey);
    }
}

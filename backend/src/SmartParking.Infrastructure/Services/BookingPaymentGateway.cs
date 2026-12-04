using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using SmartParking.Application.Common.Interfaces;
using SmartParking.Application.Common.Security;

namespace SmartParking.Infrastructure.Services;

public sealed class BookingPaymentGateway : IBookingPaymentGateway
{
    private const string LocalPaymentServiceUrl = "http://localhost:5183";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public BookingPaymentGateway(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    public async Task<BookingPaymentLink> CreateBookingPaymentLinkAsync(
        long bookingId, decimal amount, string plateNumber, DateTime startTime, CancellationToken ct = default)
    {
        var secret = _configuration[$"{PaymentServiceSignature.SectionName}:SharedSecret"];
        if (!PaymentServiceSignature.IsSecretUsable(secret))
            throw new InvalidOperationException("Chưa cấu hình khóa tích hợp Payment Service trên Core.");

        var baseUrl = PaymentServiceEndpoint.Resolve(_configuration) ?? LocalPaymentServiceUrl;
        var payload = JsonSerializer.Serialize(new { bookingId, amount, plateNumber, startTime });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{baseUrl}/api/billing/internal/booking-payment-url")
        {
            Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Add(PaymentServiceSignature.TimestampHeader, timestamp.ToString());
        request.Headers.Add(PaymentServiceSignature.SignatureHeader, PaymentServiceSignature.Compute(secret!, timestamp, payload));

        using var response = await _httpClientFactory.CreateClient(nameof(BookingPaymentGateway))
            .SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Payment Service từ chối tạo link thanh toán (HTTP {(int)response.StatusCode}).");

        var result = await response.Content.ReadFromJsonAsync<PaymentLinkResponse>(cancellationToken: ct);
        if (result == null || string.IsNullOrWhiteSpace(result.PaymentUrl) || string.IsNullOrWhiteSpace(result.InvoiceId))
            throw new InvalidOperationException("Payment Service trả về link thanh toán không hợp lệ.");
        return new BookingPaymentLink(result.PaymentUrl, result.InvoiceId);
    }

    public async Task<CounterPaymentReceipt> RecordCounterPaymentAsync(
        long sessionId, long? bookingId, string plateNumber, DateTime checkInTime,
        decimal prepaidAmount, CancellationToken ct = default)
    {
        var secret = _configuration[$"{PaymentServiceSignature.SectionName}:SharedSecret"];
        if (!PaymentServiceSignature.IsSecretUsable(secret))
            throw new PaymentGatewayException("Chưa cấu hình khóa tích hợp Payment Service trên Core.");
        var baseUrl = PaymentServiceEndpoint.Resolve(_configuration) ?? LocalPaymentServiceUrl;
        var payload = JsonSerializer.Serialize(new { sessionId, bookingId, plateNumber, checkInTime, prepaidAmount });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{baseUrl}/api/billing/internal/counter-payment")
        {
            Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Add(PaymentServiceSignature.TimestampHeader, timestamp.ToString());
        request.Headers.Add(PaymentServiceSignature.SignatureHeader,
            PaymentServiceSignature.Compute(secret!, timestamp, payload));
        using var response = await _httpClientFactory.CreateClient(nameof(BookingPaymentGateway)).SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new PaymentGatewayException(
                $"Payment Service từ chối (HTTP {(int)response.StatusCode}). {await ReadErrorMessageAsync(response, ct)}".TrimEnd());
        var result = await response.Content.ReadFromJsonAsync<CounterPaymentResponse>(cancellationToken: ct);
        if (result == null || string.IsNullOrWhiteSpace(result.InvoiceId) ||
            string.IsNullOrWhiteSpace(result.TransactionRef) || result.AmountPaid < 0 || result.TotalFee < 0)
            throw new PaymentGatewayException("Payment Service trả về biên nhận quầy không hợp lệ.");
        return new CounterPaymentReceipt(result.InvoiceId, result.TransactionRef, result.TotalFee, result.AmountPaid);
    }

    public Task<CounterQrPayment> CreateCounterQrAsync(
        long sessionId, long? bookingId, string plateNumber, DateTime checkInTime,
        decimal prepaidAmount, CancellationToken ct = default) =>
        SendCounterQrAsync("counter-qr", new { sessionId, bookingId, plateNumber, checkInTime, prepaidAmount }, ct);

    public Task<CounterQrPayment> GetCounterQrAsync(long sessionId, CancellationToken ct = default) =>
        SendCounterQrAsync("counter-qr/status", new { sessionId }, ct);

    public async Task<CounterFeeQuote> GetCounterQuoteAsync(
        long sessionId, long? bookingId, string plateNumber, DateTime checkInTime,
        decimal prepaidAmount, CancellationToken ct = default)
    {
        var quote = await SendCounterAsync<CounterFeeQuote>(
            "counter-quote", new { sessionId, bookingId, plateNumber, checkInTime, prepaidAmount }, ct);
        return quote is { TotalFee: >= 0, AmountDue: >= 0 }
            ? quote
            : throw new PaymentGatewayException("Payment Service trả về phí tạm tính không hợp lệ.");
    }

    private async Task<CounterQrPayment> SendCounterQrAsync(string path, object body, CancellationToken ct)
    {
        var result = await SendCounterAsync<CounterQrPayment>(path, body, ct);
        return string.IsNullOrWhiteSpace(result?.Status)
            ? throw new PaymentGatewayException("Payment Service trả về kết quả QR không hợp lệ.")
            : result;
    }

    private async Task<T?> SendCounterAsync<T>(string path, object body, CancellationToken ct)
    {
        var secret = _configuration[$"{PaymentServiceSignature.SectionName}:SharedSecret"];
        if (!PaymentServiceSignature.IsSecretUsable(secret))
            throw new PaymentGatewayException("Chưa cấu hình khóa tích hợp Payment Service trên Core.");
        var baseUrl = PaymentServiceEndpoint.Resolve(_configuration) ?? LocalPaymentServiceUrl;
        var payload = JsonSerializer.Serialize(body);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/billing/internal/{path}")
        {
            Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Add(PaymentServiceSignature.TimestampHeader, timestamp.ToString());
        request.Headers.Add(PaymentServiceSignature.SignatureHeader,
            PaymentServiceSignature.Compute(secret!, timestamp, payload));
        using var response = await _httpClientFactory.CreateClient(nameof(BookingPaymentGateway)).SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new PaymentGatewayException(
                $"Payment Service từ chối (HTTP {(int)response.StatusCode}). {await ReadErrorMessageAsync(response, ct)}".TrimEnd());
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
    }

    /// <summary>Chỉ lấy trường message do Payment Service chủ động trả; không đưa body lỗi thô ra giao diện.</summary>
    private static async Task<string> ReadErrorMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return body.RootElement.ValueKind == JsonValueKind.Object &&
                   body.RootElement.TryGetProperty("message", out var message) &&
                   message.ValueKind == JsonValueKind.String
                ? message.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private sealed record PaymentLinkResponse(string PaymentUrl, string InvoiceId);
    private sealed record CounterPaymentResponse(string InvoiceId, string TransactionRef, decimal TotalFee, decimal AmountPaid);
}

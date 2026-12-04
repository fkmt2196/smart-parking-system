using System.Globalization;
using System.Text;
using System.Text.Json;
using Application.Interfaces.PayOS;
using Infrastructure.Features.PayOS.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Features.PayOS.Counter;

public sealed class CoreClearanceClient(HttpClient http, IConfiguration configuration, ILogger<CoreClearanceClient> logger)
    : ICoreClearanceClient
{
    public async Task<bool> ClearSessionAsync(long sessionId, decimal amount, decimal totalFee, string transactionRef,
        string paymentMethod, DateTime paidAtUtc, CancellationToken ct)
    {
        var secret = configuration["PaymentService:SharedSecret"];
        if (!PaymentRequestSignature.IsSecretUsable(secret)) return false;
        var baseUrl = configuration["Services:Core:BaseUrl"] ?? "http://localhost:5296/";
        var body = JsonSerializer.Serialize(new { sessionId, amount, totalFee, transactionRef, paymentMethod, paidAt = paidAtUtc });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/api/internal/payment-clearances")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Payment-Timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("X-Payment-Signature", PaymentRequestSignature.Compute(secret!, timestamp, body));
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("Core rejected clearance for session {SessionId}: HTTP {Status}.", sessionId, (int)response.StatusCode);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Core clearance for session {SessionId} failed.", sessionId);
            return false;
        }
    }
}

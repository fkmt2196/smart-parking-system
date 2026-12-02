using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net.Http.Json;

namespace SmartParking.Api.Controllers;

/// <summary>
/// Passes the customer-facing PayOS subscription routes through Core to the Payment Service.
/// Payment Service remains responsible for authentication and payment rules.
/// </summary>
[ApiController]
[Route("api/payments/payos")]
[AllowAnonymous]
public sealed class PayOSProxyController(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<PayOSProxyController> logger) : ControllerBase
{
    private static readonly HashSet<string> HopByHopHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection", "Keep-Alive", "Proxy-Authenticate", "Proxy-Authorization",
        "TE", "Trailer", "Transfer-Encoding", "Upgrade", "Host"
    };

    [HttpPost("subscriptions")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> ProxyCreateSubscription(
        [FromBody] CreatePayOSSubscriptionRequest request,
        [FromHeader(Name = "Idempotency-Key"), Required] string idempotencyKey,
        CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, JsonContent.Create(request), idempotencyKey, cancellationToken);

    [HttpGet("subscriptions/{orderCode:long}")]
    public Task<IActionResult> ProxyGetSubscription(long orderCode, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, null, null, cancellationToken);

    private async Task<IActionResult> ForwardAsync(
        HttpMethod method,
        HttpContent? content,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var paymentServiceUrl = configuration["PAYMENT_SERVICE_URL"]
            ?? configuration["PaymentService:BaseUrl"];
        if (!Uri.TryCreate(paymentServiceUrl, UriKind.Absolute, out var paymentServiceUri) ||
            (paymentServiceUri.Scheme != Uri.UriSchemeHttp && paymentServiceUri.Scheme != Uri.UriSchemeHttps))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { code = "PAYMENT_SERVICE_NOT_CONFIGURED" });
        }

        var targetUri = new Uri(
            $"{paymentServiceUri.ToString().TrimEnd('/')}{Request.Path}{Request.QueryString}");
        using var requestMessage = new HttpRequestMessage(method, targetUri);
        requestMessage.Content = content;
        if (Request.Headers.TryGetValue("Authorization", out var authorization))
            requestMessage.Headers.TryAddWithoutValidation("Authorization", authorization.ToArray());
        if (Request.Headers.TryGetValue("Accept", out var accept))
            requestMessage.Headers.TryAddWithoutValidation("Accept", accept.ToArray());
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
            requestMessage.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);

        try
        {
            using var upstreamResponse = await httpClientFactory.CreateClient()
                .SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            Response.StatusCode = (int)upstreamResponse.StatusCode;
            CopyHeaders(upstreamResponse.Headers, Response.Headers);
            CopyHeaders(upstreamResponse.Content.Headers, Response.Headers);
            Response.Headers.Remove("transfer-encoding");

            await upstreamResponse.Content.CopyToAsync(Response.Body, cancellationToken);
            return new EmptyResult();
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Unable to forward PayOS subscription request to Payment Service.");
            return StatusCode(StatusCodes.Status502BadGateway, new { code = "PAYMENT_SERVICE_UNAVAILABLE" });
        }
    }

    private static void CopyHeaders(IEnumerable<KeyValuePair<string, IEnumerable<string>>> source, IHeaderDictionary destination)
    {
        foreach (var header in source)
        {
            if (!HopByHopHeaders.Contains(header.Key))
                destination[header.Key] = header.Value.ToArray();
        }
    }
}

public sealed record CreatePayOSSubscriptionRequest(long PlanId, long VehicleId);

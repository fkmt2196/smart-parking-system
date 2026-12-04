using System.Text.Json;
using Application.Services.PayOS;
using Infrastructure.Features.PayOS.Security;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>QR chuyển khoản tại cổng ra. Chỉ Core gọi được, xác thực bằng HMAC dùng chung.</summary>
[ApiController]
[Route("api/billing/internal/counter-qr")]
public sealed class CounterQrController(CounterQrPaymentService payments, IConfiguration configuration) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    [HttpPost]
    public Task<IActionResult> Create(CancellationToken ct) =>
        RunAsync(request => payments.CreateAsync(Validated(request), ct), ct);

    [HttpPost("/api/billing/internal/counter-quote")]
    public Task<IActionResult> Quote(CancellationToken ct) =>
        RunAsync(request => payments.QuoteAsync(Validated(request), ct), ct);

    [HttpPost("status")]
    public Task<IActionResult> Status(CancellationToken ct) => RunAsync(request => payments.CheckAsync(request.SessionId, ct), ct);

    private static CounterQrRequest Validated(CounterQrRequest request) =>
        string.IsNullOrWhiteSpace(request.PlateNumber) || request.PrepaidAmount < 0 ||
        request.PrepaidAmount > 100_000_000 || request.CheckInTime >= DateTime.UtcNow
            ? throw new CounterQrException(400, "Thông tin thanh toán tại quầy không hợp lệ.")
            : request;

    private async Task<IActionResult> RunAsync<T>(Func<CounterQrRequest, Task<T>> action, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var raw = await reader.ReadToEndAsync(ct);
        if (!PaymentRequestSignature.Verify(configuration["PaymentService:SharedSecret"],
                Request.Headers["X-Payment-Timestamp"], Request.Headers["X-Payment-Signature"], raw))
            return Unauthorized(new { message = "Chữ ký Core không hợp lệ." });

        CounterQrRequest? request;
        try { request = JsonSerializer.Deserialize<CounterQrRequest>(raw, Json); }
        catch (JsonException) { return BadRequest(new { message = "Body không hợp lệ." }); }
        if (request is null || request.SessionId <= 0) return BadRequest(new { message = "Body không hợp lệ." });

        try { return Ok(await action(request)); }
        catch (CounterQrException ex) { return StatusCode(ex.StatusCode, new { message = ex.Message }); }
    }
}

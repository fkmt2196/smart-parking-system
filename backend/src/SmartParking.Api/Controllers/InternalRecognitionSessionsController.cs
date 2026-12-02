using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Application.Common.Interfaces;

namespace SmartParking.Api.Controllers;

/// <summary>
/// Internal endpoint dành riêng cho recognition-service lấy danh sách phiên đỗ đang mở của một bãi.
/// Xác thực bằng SHA-256 hash của Recognition:InternalKey trong header X-Recognition-Service-Key.
/// KHÔNG chấp nhận JWT. Endpoint này không public ra ngoài.
/// </summary>
[ApiController]
[Route("api/internal/recognition-sessions")]
[AllowAnonymous]
public class InternalRecognitionSessionsController(
    IApplicationDbContext context,
    IConfiguration configuration) : ControllerBase
{
    private const string KeyHeader = "X-Recognition-Service-Key";

    /// <summary>
    /// Trả về danh sách phiên đỗ ACTIVE/PAID của một bãi dùng để match biển số khi checkout.
    /// </summary>
    [HttpGet("{lotId:int}")]
    [ProducesResponseType(typeof(IReadOnlyList<OpenSessionForRecognitionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetActiveSessions(int lotId, CancellationToken ct)
    {
        // Validate internal service key (hash so sánh thời gian cố định để chống timing attack)
        var internalKey = configuration["Recognition:InternalKey"]
            ?? Environment.GetEnvironmentVariable("RECOGNITION_INTERNAL_KEY");

        if (string.IsNullOrWhiteSpace(internalKey))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { code = "RECOGNITION_KEY_NOT_CONFIGURED", message = "Recognition:InternalKey chưa được cấu hình." });

        if (!Request.Headers.TryGetValue(KeyHeader, out var suppliedHash) || suppliedHash.Count != 1)
            return Unauthorized(new { code = "MISSING_SERVICE_KEY", message = "Thiếu header X-Recognition-Service-Key." });

        var expectedHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(internalKey))).ToLowerInvariant();

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expectedHash),
                Encoding.UTF8.GetBytes(suppliedHash.ToString().ToLowerInvariant())))
            return Unauthorized(new { code = "INVALID_SERVICE_KEY", message = "Service key không hợp lệ." });

        var sessions = await context.ParkingSessions
            .AsNoTracking()
            .Where(s => s.LotId == lotId
                     && (s.Status == "ACTIVE" || s.Status == "PAID"))
            .OrderBy(s => s.CheckInTime)
            .Select(s => new OpenSessionForRecognitionDto(s.Id, s.PlateNumber, s.Status, s.IsMonthlyPass))
            .ToListAsync(ct);

        return Ok(sessions);
    }
}

/// <summary>DTO trả về cho recognition-service để match biển số và nhận biết vé tháng.</summary>
public sealed record OpenSessionForRecognitionDto(
    long Id,
    string PlateNumber,
    string Status,
    bool IsMonthlyPass);

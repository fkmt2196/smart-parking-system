using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Application.Common.Interfaces;
using SmartParking.Application.Common.Models;
using SmartParking.Application.DTOs.Sessions;
using SmartParking.Domain.Constants;

namespace SmartParking.Api.Controllers;

[ApiController]
[Route("api/v1/parking-sessions")]
[Produces("application/json")]
public class ParkingSessionsController : ControllerBase
{
    private readonly IParkingSessionService _sessionService;
    private readonly IStaffLotAssignmentService _assignmentService;
    private readonly ILogger<ParkingSessionsController> _logger;

    public ParkingSessionsController(
        IParkingSessionService sessionService,
        IStaffLotAssignmentService assignmentService,
        ILogger<ParkingSessionsController> logger)
    {
        _sessionService = sessionService;
        _assignmentService = assignmentService;
        _logger = logger;
    }

    /// <summary>
    /// Nhận xe vãng lai tại cổng. Xe có booking phải được xác minh trực tiếp tại ô đỗ.
    /// </summary>
    [HttpPost("check-in")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CheckIn([FromBody] CheckInRequestDto request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        if (request.EntryRecognitionId.HasValue
            && !await HttpContext.RequestServices.GetRequiredService<IParkingAuthorizationService>()
                .CanOperateGateAsync(actorId ?? 0, actorRole, request.LotId, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "You are not assigned to gate duty at this parking lot." });

        var (success, message, session) = await _sessionService.CheckInAsync(request, actorId, actorRole, clientIp, ct);
        if (!success)
        {
            if (message == SmartParking.Infrastructure.Services.ParkingSessionService.LegacyCheckInRetiredMessage)
                return StatusCode(StatusCodes.Status403Forbidden, new { code = "MONTHLY_PASS_REQUIRED", message });
            if (message.Contains("không có quyền"))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            }
            if (message.Contains("Không tìm thấy"))
            {
                return NotFound(new { message });
            }
            if (message.Contains("chưa kết thúc (ACTIVE/PAID)")
                || message.Contains("hiện đang được phân công")
                || message.Contains("hết chỗ khả dụng")
                || message.Contains("đã hết chỗ")
                || message.Contains("booking đang chờ"))
            {
                return Conflict(new { message });
            }
            return BadRequest(new { message });
        }

        return CreatedAtAction(nameof(GetSessionById), new { id = session!.Id }, new
        {
            message,
            data = session
        });
    }

    /// <summary>
    /// Staff trực cổng xác nhận xe đến theo booking và chuyển phiên xe sang hàng chờ điều phối.
    /// </summary>
    [HttpPost("bookings/{bookingId:long}/check-in-at-gate")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CheckInBookingAtGate(
        long bookingId,
        [FromBody] CheckInBookingRequestDto request,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        var (success, message, session) = await _sessionService.CheckInBookingAtGateAsync(
            bookingId, request, actorId, actorRole, clientIp, ct);
        if (!success)
        {
            if (message.Contains("không có quyền"))
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            if (message.Contains("Không tìm thấy"))
                return NotFound(new { message });
            if (message.Contains("không còn chờ")
                || message.Contains("đã hết hạn")
                || message.Contains("đã có phiên"))
                return Conflict(new { message });
            return BadRequest(new { message });
        }

        return CreatedAtAction(nameof(GetSessionById), new { id = session!.Id }, new
        {
            message,
            data = session
        });
    }

    /// <summary>
    /// Staff điều phối gán ô cụ thể cho booking đã qua cổng và cập nhật trạng thái xe đang đỗ.
    /// </summary>
    [HttpPost("{sessionId:long}/assign-booking-slot")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AssignBookingSlot(
        long sessionId,
        [FromBody] AssignBookingSlotRequestDto request,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        var (success, message, session) = await _sessionService.AssignBookingSlotAsync(
            sessionId, request, actorId, actorRole, clientIp, ct);
        if (!success)
        {
            if (message.Contains("không có quyền") || message.Contains("ngoài tầng hoặc khu vực"))
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            if (message.Contains("Không tìm thấy"))
                return NotFound(new { message });
            if (message.Contains("không còn chờ") || message.Contains("vừa được"))
                return Conflict(new { message });
            return BadRequest(new { message });
        }

        return Ok(new { message, data = session });
    }

    /// <summary>
    /// Staff xác minh booking, biển số, ảnh và ô xe đã đỗ; tạo phiên và cập nhật ô sang OCCUPIED trong cùng giao dịch.
    /// </summary>
    [HttpPost("bookings/{bookingId:long}/confirm-parked")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmBookingParked(
        long bookingId,
        [FromBody] ConfirmBookingParkedRequestDto request,
        CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        var (success, message, session) = await _sessionService.ConfirmBookingParkedAsync(
            bookingId, request, actorId, actorRole, clientIp, ct);

        if (!success)
        {
            if (message.Contains("không có quyền"))
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            if (message.Contains("Không tìm thấy"))
                return NotFound(new { message });
            if (message.Contains("không còn chờ")
                || message.Contains("đã hết hạn")
                || message.Contains("đang hoạt động")
                || message.Contains("đang được xe")
                || message.Contains("đã được phân"))
                return Conflict(new { message });
            return BadRequest(new { message });
        }

        return CreatedAtAction(nameof(GetSessionById), new { id = session!.Id }, new
        {
            message,
            data = session
        });
    }

    /// <summary>
    /// Check-out xe rời bãi sau khi AI nhận diện và staff xác nhận biển số tại cổng.
    /// Chuyển trạng thái phiên sang COMPLETED và giải phóng ô đỗ về EMPTY nếu trước đó có xe đỗ.
    /// Dành cho ADMIN hoặc MANAGER/STAFF được phân công tại bãi đỗ xe này.
    /// </summary>
    [HttpPost("{id:long}/check-out")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CheckOut(long id, [FromBody] CheckOutRequestDto request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        if (!request.ExitRecognitionId.HasValue && string.IsNullOrWhiteSpace(request.TicketCode)
            && actorId.HasValue)
        {
            var candidate = await _sessionService.GetSessionByIdAsync(id, actorId, actorRole, ct);
            if (candidate is not null
                && !await HttpContext.RequestServices.GetRequiredService<IParkingAuthorizationService>()
                    .CanOperateGateAsync(actorId.Value, actorRole, candidate.LotId, ct))
                return StatusCode(StatusCodes.Status403Forbidden, new { message = "You are not assigned to gate duty at this parking lot." });
        }

        var (success, message, session) = await _sessionService.CheckOutAsync(id, request, actorId, actorRole, clientIp, ct);
        if (!success)
        {
            if (message.Contains("không có quyền"))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            }
            if (message.Contains("Không tìm thấy"))
            {
                return NotFound(new { message });
            }
            return BadRequest(new { message });
        }

        return Ok(new
        {
            message,
            data = session
        });
    }

    /// <summary>
    /// Báo cáo lưu lượng và doanh thu tháng.
    /// Manager chỉ được xem các bãi được phân công quản lý; Admin xem toàn hệ thống.
    /// </summary>
    [HttpGet("monthly-stats")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager}")]
    [ProducesResponseType(typeof(MonthlyTrafficStatsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMonthlyStats([FromQuery] int? year, [FromQuery] int? month, [FromQuery] int? lotId, CancellationToken ct)
    {
        var role = User.FindFirst(ClaimTypes.Role)?.Value;
        var userId = GetCurrentUserId();
        if (!userId.HasValue) return Unauthorized();

        var now = DateTime.UtcNow.AddHours(7);
        var y = year ?? now.Year;
        var m = month ?? now.Month;
        if (y < 2000 || y > 2100 || m < 1 || m > 12)
        {
            return BadRequest(new { message = "Năm hoặc tháng không hợp lệ." });
        }

        IReadOnlyList<int>? allowedLotIds = null;
        if (role == Roles.Manager)
        {
            var myLots = await _assignmentService.GetMyAssignedLotsAsync(userId.Value, ct);
            var myLotIds = myLots.Select(l => l.LotId).Distinct().ToList();

            if (lotId.HasValue)
            {
                if (!myLotIds.Contains(lotId.Value))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Bạn không có quyền quản lý bãi xe này." });
                }
            }
            else
            {
                if (myLotIds.Count == 0)
                {
                    var daysInMonth = DateTime.DaysInMonth(y, m);
                    return Ok(new
                    {
                        message = "Thống kê doanh thu và lưu lượng tháng thành công.",
                        data = new MonthlyTrafficStatsDto
                        {
                            Year = y,
                            Month = m,
                            LotId = null,
                            TotalCheckIns = 0,
                            TotalCheckOuts = 0,
                            TotalRevenue = 0,
                            Days = Enumerable.Range(1, daysInMonth)
                                .Select(d => new DailyTrafficDto { Date = new DateTime(y, m, d).ToString("yyyy-MM-dd") })
                                .ToList(),
                            CheckInsByHour = new int[24],
                            RecentTransactions = []
                        }
                    });
                }
                allowedLotIds = myLotIds;
            }
        }
        var data = await _sessionService.GetMonthlyTrafficStatsAsync(y, m, lotId, allowedLotIds, ct);
        return Ok(new
        {
            message = "Thống kê doanh thu và lưu lượng tháng thành công.",
            data
        });
    }

    /// <summary>
    /// Lấy danh sách các phiên đỗ xe đang hoạt động (ACTIVE/PAID).
    /// ADMIN có thể xem toàn bộ; MANAGER/STAFF tự động lọc theo các bãi được phân công.
    /// </summary>
    [HttpGet("active")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(PagedResult<ParkingSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetActiveSessions([FromQuery] ParkingSessionFilterDto filter, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;

        var result = await _sessionService.GetActiveSessionsAsync(filter, currentUserId, actorRole, ct);
        return Ok(new
        {
            message = "Lấy danh sách phiên đỗ đang hoạt động thành công.",
            data = result
        });
    }

    /// <summary>
    /// Lấy lịch sử phiên đỗ xe của chính người dùng đang đăng nhập (USER).
    /// </summary>
    [HttpGet("my-sessions")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.User}")]
    [ProducesResponseType(typeof(PagedResult<ParkingSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMySessions([FromQuery] ParkingSessionFilterDto filter, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();
        if (!currentUserId.HasValue)
        {
            return Unauthorized(new { message = "Không xác định được danh tính người dùng." });
        }

        var result = await _sessionService.GetUserSessionsAsync(currentUserId.Value, filter, ct);
        return Ok(new
        {
            message = "Lấy lịch sử phiên đỗ xe thành công.",
            data = result
        });
    }

    /// <summary>
    /// Xem chi tiết một phiên đỗ xe theo ID.
    /// ADMIN: xem toàn bộ; MANAGER/STAFF: xem nếu phiên thuộc bãi được phân công; USER: xem nếu phiên thuộc xe của mình.
    /// </summary>
    [HttpGet("{id:long}")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff},{Roles.User}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSessionById(long id, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;

        var session = await _sessionService.GetSessionByIdAsync(id, currentUserId, actorRole, ct);
        if (session == null)
        {
            return NotFound(new { message = $"Không tìm thấy phiên đỗ xe với ID: {id} hoặc bạn không có quyền truy cập." });
        }

        return Ok(new
        {
            message = "Lấy chi tiết phiên đỗ xe thành công.",
            data = session
        });
    }

    /// <summary>
    /// Tra cứu phiên đỗ đang hoạt động theo biển số xe.
    /// ADMIN: xem toàn bộ; MANAGER/STAFF: xem nếu phiên thuộc bãi được phân công; USER: xem nếu phiên thuộc xe của mình.
    /// </summary>
    [HttpGet("by-plate/{plateNumber}/active")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff},{Roles.User}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetActiveSessionByPlate(string plateNumber, CancellationToken ct)
    {
        var currentUserId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;

        var session = await _sessionService.GetActiveSessionByPlateAsync(plateNumber, currentUserId, actorRole, ct);
        if (session == null)
        {
            return NotFound(new { message = $"Không tìm thấy phiên đang đỗ cho biển số '{plateNumber}' hoặc bạn không có quyền truy cập." });
        }

        return Ok(new
        {
            message = "Tra cứu phiên đang đỗ thành công.",
            data = session
        });
    }

    /// <summary>
    /// Lấy danh sách các phiên đỗ đang chờ gán/xác minh ô đỗ (xe vãng lai đã check-in qua cổng nhưng chưa được gán ô).
    /// Dành cho ADMIN, MANAGER hoặc STAFF có quyền SLOT_VERIFIER tại bãi đỗ xe này.
    /// </summary>
    [HttpGet("unmatched")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(IReadOnlyList<UnmatchedSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetUnmatchedSessions([FromQuery] int lotId, CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;

        var result = await _sessionService.GetUnmatchedSessionsAsync(lotId, actorId, actorRole, ct);
        return Ok(new
        {
            message = "Lấy danh sách phiên chờ xếp ô thành công.",
            data = result
        });
    }

    /// <summary>
    /// Lấy danh sách các ô đỗ đang có trạng thái vật lý OCCUPIED nhưng chưa được liên kết với phiên gửi xe ACTIVE/PAID nào.
    /// Dành cho ADMIN, MANAGER hoặc STAFF có quyền SLOT_VERIFIER tại bãi đỗ xe này.
    /// </summary>
    [HttpGet("unmatched-occupied-slots")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(IReadOnlyList<UnmatchedSlotDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetUnmatchedOccupiedSlots([FromQuery] int lotId, CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;

        var result = await _sessionService.GetUnmatchedOccupiedSlotsAsync(lotId, actorId, actorRole, ct);
        return Ok(new
        {
            message = "Lấy danh sách ô đỗ có xe chưa đối soát thành công.",
            data = result
        });
    }

    [HttpPost("sensor-occupied-slots/{slotId:long}/confirm")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    public async Task<IActionResult> ConfirmSensorOccupiedSlot(long slotId, [FromBody] ConfirmSensorOccupiedSlotRequestDto request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? string.Empty;
        var result = await _sessionService.ConfirmSensorOccupiedSlotAsync(slotId, request.PlateNumber,
            actorId, actorRole, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        if (!result.Success)
            return result.Message.Contains("không được phân công", StringComparison.OrdinalIgnoreCase)
                ? StatusCode(StatusCodes.Status403Forbidden, new { message = result.Message })
                : BadRequest(new { message = result.Message });
        return Ok(new { message = result.Message, data = result.Data });
    }

    /// <summary>
    /// Nhân viên xác minh và liên kết phiên gửi xe vào ô đỗ thực tế.
    /// Cập nhật ô đỗ sang OCCUPIED và hoàn tất lệnh điều phối.
    /// Dành cho ADMIN, MANAGER hoặc STAFF có quyền SLOT_VERIFIER tại bãi đỗ xe này.
    /// </summary>
    [HttpPost("{id:long}/verify-slot")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VerifySessionSlot(long id, [FromBody] VerifySessionSlotRequestDto request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        var (success, message, session) = await _sessionService.VerifySessionSlotAsync(id, request, actorId, actorRole, clientIp, ct);
        if (!success)
        {
            if (message.Contains("không có quyền"))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            }
            if (message.Contains("Không tìm thấy"))
            {
                return NotFound(new { message });
            }
            if (message.Contains("Không thể gán trùng lặp") || message.Contains("hiện đang được liên kết"))
            {
                return Conflict(new { message });
            }
            return BadRequest(new { message });
        }

        return Ok(new
        {
            message,
            data = session
        });
    }

    /// <summary>
    /// Nhân viên ghi nhận xe đỗ sai ô và điều chỉnh sang ô thực tế.
    /// Giải phóng ô cũ về EMPTY, chuyển ô thực tế sang OCCUPIED, và cập nhật lệnh điều phối sang WRONG_SLOT với audit trail.
    /// Dành cho ADMIN, MANAGER hoặc STAFF có quyền SLOT_VERIFIER tại bãi đỗ xe này.
    /// </summary>
    [HttpPost("{id:long}/report-wrong-slot")]
    [Authorize(Roles = $"{Roles.Admin},{Roles.Manager},{Roles.Staff}")]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReportWrongSlot(long id, [FromBody] ReportWrongSlotSessionRequestDto request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        var (success, message, session) = await _sessionService.ReportSessionWrongSlotAsync(id, request, actorId, actorRole, clientIp, ct);
        if (!success)
        {
            if (message.Contains("không có quyền"))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            }
            if (message.Contains("Không tìm thấy"))
            {
                return NotFound(new { message });
            }
            if (message.Contains("đang được liên kết với phiên") || message.Contains("Vui lòng xử lý xung đột"))
            {
                return Conflict(new { message });
            }
            return BadRequest(new { message });
        }

        return Ok(new
        {
            message,
            data = session
        });
    }

    /// <summary>
    /// Ghi nhận xác nhận thanh toán hoàn tất (Financial Clearance) từ module Thanh toán của Nam Anh.
    /// Cập nhật TotalFee, PaidAt, chuyển trạng thái sang PAID để đủ điều kiện mở cổng khi check-out.
    /// Dành cho Quản trị viên (ADMIN) hoặc Dịch vụ Thanh toán hệ thống.
    /// </summary>
    [HttpPost("{id:long}/payment-clearance")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(typeof(ParkingSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordPaymentClearance(long id, [FromBody] PaymentClearanceRequestDto request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var actorId = GetCurrentUserId();
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Admin;
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();

        var (success, message, session) = await _sessionService.RecordPaymentClearanceAsync(
            id, request.AmountPaid, request.TransactionRef, request.PaymentMethod, actorId, actorRole, clientIp, isTrustedPaymentServerFlow: false, ct);

        if (!success)
        {
            if (message.Contains("PAYMENT INTEGRATION BLOCKED"))
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { code = "PAYMENT_INTEGRATION_BLOCKED", message });
            }
            if (message.Contains("không có quyền") || message.Contains("Chỉ Quản trị viên"))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { message });
            }
            if (message.Contains("Không tìm thấy"))
            {
                return NotFound(new { message });
            }
            if (message.Contains("đã kết thúc") || message.Contains("đã bị hủy") || message.Contains("đã được sử dụng"))
            {
                return Conflict(new { message });
            }
            return BadRequest(new { message });
        }

        return Ok(new
        {
            message,
            data = session
        });
    }

    [HttpPost("{id:long}/counter-payment")]
    [Authorize(Roles = $"{Roles.Manager},{Roles.Staff}")]
    public async Task<IActionResult> RecordCounterPayment(long id, CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        if (actorId == null) return Unauthorized(new { message = "Không xác định được người dùng." });
        var actorRole = User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Staff;
        var (success, message, receipt) = await _sessionService.RecordCounterPaymentAsync(id, actorId, actorRole, ct);
        if (!success) return BadRequest(new { message });
        return Ok(new { message, data = receipt });
    }

    [HttpGet("{id:long}/counter-quote")]
    [Authorize(Roles = $"{Roles.Manager},{Roles.Staff}")]
    public async Task<IActionResult> GetCounterQuote(long id, CancellationToken ct)
    {
        var actorId = GetCurrentUserId();
        if (actorId == null) return Unauthorized(new { message = "Không xác định được người dùng." });
        var (success, message, quote) = await _sessionService.QuoteCounterFeeAsync(
            id, actorId, User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Staff, ct);
        if (!success) return BadRequest(new { message });
        return Ok(new { message, data = quote });
    }

    [HttpPost("{id:long}/counter-qr")]
    [Authorize(Roles = $"{Roles.Manager},{Roles.Staff}")]
    public Task<IActionResult> CreateCounterQr(long id, CancellationToken ct) =>
        CounterQrAsync((actorId, role) => _sessionService.CreateCounterQrAsync(id, actorId, role, ct));

    [HttpGet("{id:long}/counter-qr")]
    [Authorize(Roles = $"{Roles.Manager},{Roles.Staff}")]
    public Task<IActionResult> GetCounterQr(long id, CancellationToken ct) =>
        CounterQrAsync((actorId, role) => _sessionService.CheckCounterQrAsync(id, actorId, role, ct));

    private async Task<IActionResult> CounterQrAsync(
        Func<long, string, Task<(bool Success, string Message, CounterQrPayment? Data)>> action)
    {
        var actorId = GetCurrentUserId();
        if (actorId == null) return Unauthorized(new { message = "Không xác định được người dùng." });
        var (success, message, qr) = await action(actorId.Value, User.FindFirst(ClaimTypes.Role)?.Value ?? Roles.Staff);
        if (!success) return BadRequest(new { message });
        return Ok(new { message, data = qr });
    }

    private long? GetCurrentUserId()
    {
        var claimValue = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;

        if (long.TryParse(claimValue, out var userId))
        {
            return userId;
        }

        return null;
    }
}

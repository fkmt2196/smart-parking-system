using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ParkingOperations.Application.UseCases.ShiftManagement;

namespace ParkingOperations.WebAPI.Controllers;

/// <summary>Ca của chính Staff đang đăng nhập: xem, Clock-in, Clock-out.</summary>
[ApiController]
[Route("api/v1/operations/staff")]
[Produces("application/json")]
[Authorize(Roles = "STAFF")]
public sealed class StaffShiftsController(IStaffShiftService service) : ControllerBase
{
    [HttpGet("my-shifts")]
    public async Task<IActionResult> MyShifts([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
    {
        if (!TryActor(out var staffId)) return Unauthorized(new { message = "Không xác định được người dùng từ access token." });
        try { return Ok(new { data = await service.ListMineAsync(staffId, from, to, ct) }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("shifts/{shiftId:guid}")]
    public async Task<IActionResult> Get(Guid shiftId, CancellationToken ct) =>
        TryActor(out var staffId) ? ToResult(await service.GetMineAsync(shiftId, staffId, ct)) : NoActor();

    [HttpPost("shifts/{shiftId:guid}/clock-in")]
    public async Task<IActionResult> ClockIn(Guid shiftId, CancellationToken ct) =>
        TryActor(out var staffId) ? ToResult(await service.ClockInAsync(shiftId, staffId, ct)) : NoActor();

    [HttpPost("shifts/{shiftId:guid}/clock-out")]
    public async Task<IActionResult> ClockOut(Guid shiftId, [FromBody] ClockOutRequest? request, CancellationToken ct) =>
        TryActor(out var staffId) ? ToResult(await service.ClockOutAsync(shiftId, staffId, request ?? new ClockOutRequest(), ct)) : NoActor();

    private IActionResult ToResult(StaffShiftResult result) =>
        result.Success ? Ok(new { message = result.Message, data = result.Data })
                       : StatusCode(result.StatusCode, new { message = result.Message });

    private IActionResult NoActor() => Unauthorized(new { message = "Không xác định được người dùng từ access token." });

    private bool TryActor(out long staffId)
    {
        var value = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        return long.TryParse(value, out staffId) && staffId > 0;
    }
}

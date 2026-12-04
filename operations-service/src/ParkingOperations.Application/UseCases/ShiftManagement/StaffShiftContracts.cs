using System.ComponentModel.DataAnnotations;
using ParkingOperations.Domain.Entities;

namespace ParkingOperations.Application.UseCases.ShiftManagement;

public sealed class ClockOutRequest
{
    // Tiền mặt Staff bàn giao lúc kết thúc ca. Không bắt buộc, không âm.
    [Range(0, 100_000_000_000)] public decimal? HandoverCashAmount { get; init; }
}

public sealed record StaffShiftDto(
    Guid ShiftId, Guid AssignmentId, int LotId, DateOnly BusinessDate, string ShiftCode,
    DateTime StartsAtUtc, DateTime EndsAtUtc, string ShiftStatus, string DutyCode, string Status,
    DateTime? ClockInAtUtc, DateTime? ClockOutAtUtc, decimal? HandoverCashAmount, string? Note = null)
{
    public static StaffShiftDto From(ParkingShift shift, ShiftAssignment assignment) => new(
        shift.Id, assignment.Id, shift.LotId, shift.BusinessDate, shift.Code, shift.StartsAtUtc, shift.EndsAtUtc,
        shift.Status, assignment.DutyCode, assignment.Status, assignment.ClockInAtUtc, assignment.ClockOutAtUtc,
        assignment.HandoverCashAmount, assignment.AssignmentNote);
}

public sealed record StaffShiftResult(bool Success, int StatusCode, string Message, StaffShiftDto? Data = null);

public interface IStaffShiftService
{
    /// <summary>Ca của chính Staff. Không truyền from/to thì lấy từ 7 ngày trước tới 14 ngày sau.</summary>
    Task<IReadOnlyList<StaffShiftDto>> ListMineAsync(long staffId, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<StaffShiftResult> GetMineAsync(Guid shiftId, long staffId, CancellationToken ct);
    Task<StaffShiftResult> ClockInAsync(Guid shiftId, long staffId, CancellationToken ct);
    Task<StaffShiftResult> ClockOutAsync(Guid shiftId, long staffId, ClockOutRequest request, CancellationToken ct);
}

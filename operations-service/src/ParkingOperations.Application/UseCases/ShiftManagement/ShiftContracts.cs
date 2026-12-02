using System.ComponentModel.DataAnnotations;
using ParkingOperations.Domain.Entities;

namespace ParkingOperations.Application.UseCases.ShiftManagement;

public sealed class CreateShiftRequest : IValidatableObject
{
    [Range(1, int.MaxValue)] public int LotId { get; init; }
    public DateOnly BusinessDate { get; init; }
    [Required, MaxLength(20)] public string ShiftCode { get; init; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (BusinessDate == default)
            yield return new ValidationResult("businessDate phải có giá trị.", [nameof(BusinessDate)]);
        if (!ParkingShiftCodes.IsValid(ShiftCode))
            yield return new ValidationResult("shiftCode phải là MORNING, AFTERNOON hoặc NIGHT.", [nameof(ShiftCode)]);
    }
}

public sealed class AssignStaffToShiftRequest
{
    [Range(1, long.MaxValue)] public long StaffId { get; init; }
    [Required, MaxLength(32)] public string DutyCode { get; init; } = string.Empty;
    [Required(ErrorMessage = "Vui lòng nhập ghi chú phân công."), MaxLength(500)] public string Note { get; init; } = string.Empty;
}

public sealed record ShiftAssignmentDto(Guid Id, long StaffId, string DutyCode, long AssignedByManagerId, DateTime AssignedAtUtc, string? StaffName = null,
    string Status = ShiftAssignmentStatuses.Assigned, DateTime? ClockInAtUtc = null, DateTime? ClockOutAtUtc = null, decimal? HandoverCashAmount = null, string? Note = null);
public sealed record StaffOptionDto(long UserId, string UserFullName);
public sealed record ParkingShiftDto(Guid Id, int LotId, DateOnly BusinessDate, string Code, DateTime StartsAtUtc, DateTime EndsAtUtc,
    string Status, long CreatedByManagerId, DateTime CreatedAtUtc, DateTime? StartedAtUtc, DateTime? CompletedAtUtc,
    int Version, IReadOnlyList<ShiftAssignmentDto> Assignments)
{
    public static ParkingShiftDto From(ParkingShift shift, IReadOnlyDictionary<long, string>? staffNames = null) => new(
        shift.Id, shift.LotId, shift.BusinessDate, shift.Code, shift.StartsAtUtc, shift.EndsAtUtc,
        shift.Status, shift.CreatedByManagerId, shift.CreatedAtUtc, shift.StartedAtUtc,
        shift.CompletedAtUtc, shift.Version, shift.Assignments.Where(x => x.Status != ShiftAssignmentStatuses.Removed).OrderBy(x => x.StaffId)
            .Select(x => new ShiftAssignmentDto(x.Id, x.StaffId, x.DutyCode, x.AssignedByManagerId, x.AssignedAtUtc,
                staffNames is not null && staffNames.TryGetValue(x.StaffId, out var name) ? name : null,
                x.Status, x.ClockInAtUtc, x.ClockOutAtUtc, x.HandoverCashAmount, x.AssignmentNote)).ToList());
}
public sealed record ShiftWorkspaceDto(IReadOnlyList<ParkingShiftDto> Shifts, IReadOnlyList<StaffOptionDto> Staff);
public sealed record ShiftOperationResult(bool Success, int StatusCode, string Message, ParkingShiftDto? Data = null);

public interface IParkingShiftService
{
    /// <param name="from">Ngày nghiệp vụ đầu tiên cần xem. Cùng với <paramref name="to"/>; bỏ trống cả hai thì lấy 100 ca gần nhất.</param>
    Task<ShiftWorkspaceDto> LoadManagerWorkspaceAsync(int lotId, DateOnly? from, DateOnly? to, string token, CancellationToken ct);
    Task<ShiftOperationResult> CreateAsync(CreateShiftRequest request, long managerId, string token, CancellationToken ct);
    Task<ShiftOperationResult> AssignAsync(Guid shiftId, AssignStaffToShiftRequest request, long managerId, string token, CancellationToken ct);
    Task<ShiftOperationResult> RemoveAssignmentAsync(Guid shiftId, long staffId, long managerId, string? reason, string token, CancellationToken ct);
    Task<ShiftOperationResult> StartAsync(Guid shiftId, string token, CancellationToken ct);
    Task<ShiftOperationResult> CompleteAsync(Guid shiftId, string token, CancellationToken ct);
}

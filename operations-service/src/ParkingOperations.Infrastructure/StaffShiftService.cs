using Microsoft.EntityFrameworkCore;
using ParkingOperations.Application.UseCases.ShiftManagement;
using ParkingOperations.Domain.Entities;
using ParkingOperations.Persistence.Data;

namespace ParkingOperations.Infrastructure;

public sealed class StaffShiftService(OperationsDbContext db, TimeProvider? clock = null) : IStaffShiftService
{
    private const int MaxRangeDays = 62;
    private DateTime NowUtc => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<StaffShiftDto>> ListMineAsync(long staffId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (from.HasValue != to.HasValue)
            throw new ArgumentException("Hãy truyền cả from và to.");
        var today = DateOnly.FromDateTime(NowUtc.AddHours(7));
        var start = from ?? today.AddDays(-7);
        var end = to ?? today.AddDays(14);
        if (start > end)
            throw new ArgumentException("from phải trước hoặc bằng to.");
        if (end.DayNumber - start.DayNumber + 1 > MaxRangeDays)
            throw new ArgumentException($"Chỉ xem được tối đa {MaxRangeDays} ngày mỗi lần.");

        var rows = await db.ShiftAssignments.AsNoTracking().Include(x => x.Shift)
            .Where(x => x.StaffId == staffId && x.Status != ShiftAssignmentStatuses.Removed && x.Shift.BusinessDate >= start && x.Shift.BusinessDate <= end)
            .ToListAsync(ct);
        return rows.OrderBy(x => x.Shift.StartsAtUtc).Select(x => StaffShiftDto.From(x.Shift, x)).ToList();
    }

    public async Task<StaffShiftResult> GetMineAsync(Guid shiftId, long staffId, CancellationToken ct)
    {
        var assignment = await FindMineAsync(shiftId, staffId, tracking: false, ct);
        return assignment is null ? NotMine() : Ok(assignment, "OK");
    }

    public async Task<StaffShiftResult> ClockInAsync(Guid shiftId, long staffId, CancellationToken ct)
    {
        var assignment = await FindMineAsync(shiftId, staffId, tracking: true, ct);
        if (assignment is null) return NotMine();
        if (assignment.Status != ShiftAssignmentStatuses.Assigned)
            return Fail(409, "Bạn đã Clock-in ca này rồi.");
        var shift = assignment.Shift;
        if (shift.Status != ParkingShiftStatuses.InProgress)
            return Fail(409, "Quản lý chưa bắt đầu ca này.");
        var now = NowUtc;
        if (now >= shift.EndsAtUtc)
            return Fail(409, "Ca này đã hết giờ.");

        assignment.Status = ShiftAssignmentStatuses.ClockedIn;
        assignment.ClockInAtUtc = now;
        assignment.Version++;
        return await SaveAsync(assignment, "Đã Clock-in.", ct);
    }

    public async Task<StaffShiftResult> ClockOutAsync(Guid shiftId, long staffId, ClockOutRequest request, CancellationToken ct)
    {
        var assignment = await FindMineAsync(shiftId, staffId, tracking: true, ct);
        if (assignment is null) return NotMine();
        if (assignment.Status == ShiftAssignmentStatuses.Assigned)
            return Fail(409, "Bạn chưa Clock-in ca này.");
        if (assignment.Status != ShiftAssignmentStatuses.ClockedIn)
            return Fail(409, "Bạn đã Clock-out ca này rồi.");
        if (request.HandoverCashAmount is < 0)
            return Fail(400, "Số tiền bàn giao không được âm.");

        assignment.Status = ShiftAssignmentStatuses.PendingReconciliation;
        assignment.ClockOutAtUtc = NowUtc;
        assignment.HandoverCashAmount = request.HandoverCashAmount is { } cash ? decimal.Round(cash, 2) : null;
        assignment.Version++;
        return await SaveAsync(assignment, "Đã Clock-out, chờ đối soát.", ct);
    }

    private Task<ShiftAssignment?> FindMineAsync(Guid shiftId, long staffId, bool tracking, CancellationToken ct)
    {
        var query = tracking ? db.ShiftAssignments : db.ShiftAssignments.AsNoTracking();
        return query.Include(x => x.Shift).FirstOrDefaultAsync(x => x.ShiftId == shiftId && x.StaffId == staffId && x.Status != ShiftAssignmentStatuses.Removed, ct);
    }

    private async Task<StaffShiftResult> SaveAsync(ShiftAssignment assignment, string message, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Ca vừa được cập nhật bởi yêu cầu khác. Hãy tải lại dữ liệu."); }
        return Ok(assignment, message);
    }

    // Không lộ ca của người khác: không phân công cho mình thì coi như không tồn tại.
    private static StaffShiftResult NotMine() => Fail(404, "Không tìm thấy ca làm việc của bạn.");
    private static StaffShiftResult Ok(ShiftAssignment assignment, string message) => new(true, 200, message, StaffShiftDto.From(assignment.Shift, assignment));
    private static StaffShiftResult Fail(int status, string message) => new(false, status, message);
}

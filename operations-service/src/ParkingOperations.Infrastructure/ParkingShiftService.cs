using Microsoft.EntityFrameworkCore;
using ParkingOperations.Application.Common.Interfaces;
using ParkingOperations.Application.UseCases.ShiftManagement;
using ParkingOperations.Domain.Entities;
using ParkingOperations.Persistence.Data;

namespace ParkingOperations.Infrastructure;

public sealed class ParkingShiftService(OperationsDbContext db, ICoreStaffAccessClient coreAccess, TimeProvider? clock = null) : IParkingShiftService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private const int MaxWorkspaceDays = 62;
    // Cho bắt đầu ca sớm tối đa bấy nhiêu trước giờ ca. 0 = chỉ đúng giờ (ShiftDutyService cũng chỉ cho Staff làm việc trong giờ ca).
    private static readonly TimeSpan EarlyStartGrace = TimeSpan.Zero;

    private DateTime NowUtc => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public async Task<ShiftWorkspaceDto> LoadManagerWorkspaceAsync(int lotId, DateOnly? from, DateOnly? to, string token, CancellationToken ct)
    {
        if (from.HasValue != to.HasValue)
            throw new ArgumentException("Hãy truyền cả from và to.");
        if (from > to)
            throw new ArgumentException("from phải trước hoặc bằng to.");
        if (from.HasValue && to!.Value.DayNumber - from.Value.DayNumber + 1 > MaxWorkspaceDays)
            throw new ArgumentException($"Chỉ xem được tối đa {MaxWorkspaceDays} ngày mỗi lần.");

        if (!await coreAccess.IsCallerAssignedToLotAsync(token, lotId, ct))
            throw new UnauthorizedAccessException("Bạn không có quyền xem ca tại bãi này.");

        var query = db.ParkingShifts.AsNoTracking().Include(x => x.Assignments).Where(x => x.LotId == lotId);
        if (from.HasValue)
            query = query.Where(x => x.BusinessDate >= from.Value && x.BusinessDate <= to!.Value);
        var ordered = query.OrderByDescending(x => x.BusinessDate).ThenBy(x => x.StartsAtUtc);
        // Có khoảng ngày thì lấy đủ; không có thì giữ giới hạn cũ.
        var shifts = await (from.HasValue ? ordered : ordered.Take(100)).ToListAsync(ct);
        var staff = await coreAccess.GetActiveStaffAtLotAsync(token, lotId, ct);
        var names = staff.GroupBy(x => x.UserId).ToDictionary(x => x.Key, x => x.First().UserFullName);
        return new ShiftWorkspaceDto(shifts.Select(x => ParkingShiftDto.From(x, names)).ToList(), staff);
    }

    public async Task<ShiftOperationResult> CreateAsync(CreateShiftRequest request, long managerId, string token, CancellationToken ct)
    {
        if (!await coreAccess.IsCallerAssignedToLotAsync(token, request.LotId, ct))
            return Fail(403, "Bạn không được phân công quản lý bãi này.");

        var (start, end) = GetShiftWindow(request.BusinessDate, request.ShiftCode);
        if (end <= NowUtc)
            return Fail(409, "Không thể tạo ca đã kết thúc.");
        var shift = new ParkingShift
        {
            Id = Guid.NewGuid(),
            LotId = request.LotId,
            BusinessDate = request.BusinessDate,
            Code = request.ShiftCode,
            StartsAtUtc = start,
            EndsAtUtc = end,
            Status = ParkingShiftStatuses.Planned,
            CreatedByManagerId = managerId,
            CreatedAtUtc = NowUtc,
            Version = 1
        };

        db.ParkingShifts.Add(shift);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Fail(409, "Ca này đã tồn tại cho bãi và ngày nghiệp vụ đã chọn.");
        }
        return Ok(ParkingShiftDto.From(shift), "Đã tạo ca làm việc.");
    }

    public async Task<ShiftOperationResult> AssignAsync(Guid shiftId, AssignStaffToShiftRequest request, long managerId, string token, CancellationToken ct)
    {
        var shift = await db.ParkingShifts.Include(x => x.Assignments).FirstOrDefaultAsync(x => x.Id == shiftId, ct);
        if (shift is null)
            return Fail(404, "Không tìm thấy ca làm việc.");
        if (shift.Status is not (ParkingShiftStatuses.Planned or ParkingShiftStatuses.InProgress))
            return Fail(409, "Chỉ được thay đổi phân công khi ca chưa chốt.");
        if (shift.EndsAtUtc <= NowUtc)
            return Fail(409, "Ca này đã kết thúc, không thể phân công thêm.");
        if (!ParkingShiftDuties.IsValid(request.DutyCode))
            return Fail(400, "dutyCode phải là GATE, SLOT_VERIFIER hoặc BOTH.");
        if (string.IsNullOrWhiteSpace(request.Note))
            return Fail(400, "Vui lòng nhập ghi chú phân công.");
        if (!await coreAccess.IsCallerAssignedToLotAsync(token, shift.LotId, ct))
            return Fail(403, "Bạn không được phân công quản lý bãi này.");
        if (!await coreAccess.IsActiveStaffAtLotAsync(token, shift.LotId, request.StaffId, ct))
            return Fail(400, "Nhân viên phải có phân công STAFF đang hiệu lực tại bãi này trong Core.");
        if (shift.Assignments.Any(x => x.StaffId == request.StaffId && x.Status != ShiftAssignmentStatuses.Removed))
            return Fail(409, "Nhân viên đã được xếp vào ca này.");
        var clash = await db.ParkingShifts
            .Where(x => x.Id != shift.Id
                && x.StartsAtUtc < shift.EndsAtUtc && x.EndsAtUtc > shift.StartsAtUtc
                && x.Assignments.Any(a => a.StaffId == request.StaffId && a.Status != ShiftAssignmentStatuses.Removed))
            .Select(x => new { x.LotId, x.Code })
            .FirstOrDefaultAsync(ct);
        if (clash is not null)
            return Fail(409, $"Nhân viên đã được xếp ca {clash.Code} ở bãi #{clash.LotId} trùng khung giờ này. Hãy gỡ khỏi ca đó trước.");

        shift.Assignments.Add(new ShiftAssignment
        {
            Id = Guid.NewGuid(),
            ShiftId = shift.Id,
            StaffId = request.StaffId,
            DutyCode = request.DutyCode,
            AssignedByManagerId = managerId,
            AssignedAtUtc = NowUtc,
            AssignmentNote = request.Note.Trim()
        });
        shift.Version++;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Fail(409, "Ca vừa được cập nhật bởi yêu cầu khác. Hãy tải lại dữ liệu.");
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Fail(409, "Nhân viên vừa được xếp vào ca này bởi yêu cầu khác.");
        }
        return Ok(ParkingShiftDto.From(shift), "Đã phân công nhân viên vào ca.");
    }

    public async Task<ShiftOperationResult> RemoveAssignmentAsync(Guid shiftId, long staffId, long managerId, string? reason, string token, CancellationToken ct)
    {
        var shift = await db.ParkingShifts.Include(x => x.Assignments).FirstOrDefaultAsync(x => x.Id == shiftId, ct);
        if (shift is null)
            return Fail(404, "Không tìm thấy ca làm việc.");
        if (!await coreAccess.IsCallerAssignedToLotAsync(token, shift.LotId, ct))
            return Fail(403, "Bạn không được phân công quản lý bãi này.");
        if (shift.Status is not (ParkingShiftStatuses.Planned or ParkingShiftStatuses.InProgress))
            return Fail(409, "Chỉ được thay đổi phân công khi ca chưa chốt.");
        var assignment = shift.Assignments.FirstOrDefault(x => x.StaffId == staffId && x.Status != ShiftAssignmentStatuses.Removed);
        if (assignment is null)
            return Fail(404, "Nhân viên không có trong ca này.");
        if (assignment.Status is ShiftAssignmentStatuses.PendingReconciliation or ShiftAssignmentStatuses.Verified)
            return Fail(409, "Nhân viên đã Clock-out, không thể gỡ khỏi ca.");
        var clockedIn = assignment.Status == ShiftAssignmentStatuses.ClockedIn;
        var trimmedReason = reason?.Trim();
        if ((clockedIn || shift.Status == ParkingShiftStatuses.InProgress) && (trimmedReason is null || trimmedReason.Length < 3))
            return Fail(400, "Hãy nhập lý do gỡ nhân viên khỏi ca đang chạy.");
        if (trimmedReason?.Length > 500)
            return Fail(400, "Lý do tối đa 500 ký tự.");
        if (shift.Status == ParkingShiftStatuses.InProgress && shift.Assignments.Count(x => x.Status != ShiftAssignmentStatuses.Removed) == 1)
            return Fail(409, "Ca đang chạy cần ít nhất một nhân viên; hãy thêm người thay thế trước khi gỡ.");

        if (clockedIn)
        {
            // Giữ lại dòng để biết người này đã làm từ giờ nào và vì sao bị gỡ.
            assignment.Status = ShiftAssignmentStatuses.Removed;
            assignment.RemovalReason = trimmedReason;
            assignment.RemovedAtUtc = NowUtc;
            assignment.RemovedBy = managerId;
            assignment.Version++;
        }
        else
        {
            shift.Assignments.Remove(assignment);
            db.ShiftAssignments.Remove(assignment);
        }
        shift.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Ca vừa được cập nhật bởi yêu cầu khác. Hãy tải lại dữ liệu."); }
        return Ok(ParkingShiftDto.From(shift), "Đã gỡ nhân viên khỏi ca.");
    }

    public async Task<ShiftOperationResult> StartAsync(Guid shiftId, string token, CancellationToken ct)
    {
        var shift = await db.ParkingShifts.Include(x => x.Assignments).FirstOrDefaultAsync(x => x.Id == shiftId, ct);
        if (shift is null) return Fail(404, "Không tìm thấy ca làm việc.");
        if (!await coreAccess.IsCallerAssignedToLotAsync(token, shift.LotId, ct))
            return Fail(403, "Bạn không được phân công quản lý bãi này.");
        if (shift.Status != ParkingShiftStatuses.Planned)
            return Fail(409, "Chỉ ca đang được lên lịch mới có thể bắt đầu.");
        if (shift.Assignments.All(x => x.Status == ShiftAssignmentStatuses.Removed))
            return Fail(409, "Hãy phân công ít nhất một nhân viên trước khi bắt đầu ca.");
        var now = NowUtc;
        if (now >= shift.EndsAtUtc)
            return Fail(409, "Ca này đã kết thúc, không thể bắt đầu.");
        if (now < shift.StartsAtUtc - EarlyStartGrace)
            return Fail(409, $"Chưa đến giờ bắt đầu ca (từ {shift.StartsAtUtc + VietnamOffset:HH:mm dd/MM/yyyy} giờ Việt Nam).");

        shift.Status = ParkingShiftStatuses.InProgress;
        shift.StartedAtUtc = now;
        shift.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Ca vừa được cập nhật bởi yêu cầu khác. Hãy tải lại dữ liệu."); }
        return Ok(ParkingShiftDto.From(shift), "Ca đã bắt đầu.");
    }

    public async Task<ShiftOperationResult> CompleteAsync(Guid shiftId, string token, CancellationToken ct)
    {
        var shift = await db.ParkingShifts.Include(x => x.Assignments).FirstOrDefaultAsync(x => x.Id == shiftId, ct);
        if (shift is null) return Fail(404, "Không tìm thấy ca làm việc.");
        if (!await coreAccess.IsCallerAssignedToLotAsync(token, shift.LotId, ct))
            return Fail(403, "Bạn không được phân công quản lý bãi này.");
        if (shift.Status != ParkingShiftStatuses.InProgress)
            return Fail(409, "Chỉ ca đang diễn ra mới có thể chốt.");

        shift.Status = ParkingShiftStatuses.Completed;
        shift.CompletedAtUtc = NowUtc;
        shift.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Ca vừa được cập nhật bởi yêu cầu khác. Hãy tải lại dữ liệu."); }
        return Ok(ParkingShiftDto.From(shift), "Ca đã được chốt.");
    }

    private static (DateTime StartUtc, DateTime EndUtc) GetShiftWindow(DateOnly businessDate, string code)
    {
        var (startHour, endHour, endDayOffset) = code switch
        {
            ParkingShiftCodes.Morning => (5, 13, 0),
            ParkingShiftCodes.Afternoon => (13, 21, 0),
            ParkingShiftCodes.Night => (21, 5, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(code))
        };
        var localStart = new DateTimeOffset(businessDate.ToDateTime(new TimeOnly(startHour, 0)), VietnamOffset);
        var localEndDate = businessDate.AddDays(endDayOffset);
        var localEnd = new DateTimeOffset(localEndDate.ToDateTime(new TimeOnly(endHour, 0)), VietnamOffset);
        return (localStart.UtcDateTime, localEnd.UtcDateTime);
    }

    private static ShiftOperationResult Ok(ParkingShiftDto item, string message) => new(true, 200, message, item);
    private static ShiftOperationResult Fail(int status, string message) => new(false, status, message);
    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation };
}

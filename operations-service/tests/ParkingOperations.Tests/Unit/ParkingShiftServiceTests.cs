using Microsoft.EntityFrameworkCore;
using Moq;
using ParkingOperations.Application.Common.Interfaces;
using ParkingOperations.Application.UseCases.ShiftManagement;
using ParkingOperations.Domain.Entities;
using ParkingOperations.Infrastructure;
using ParkingOperations.Persistence.Data;
using Xunit;

namespace ParkingOperations.Tests.Unit;

public class ParkingShiftServiceTests
{
    private const int LotId = 10;
    private const string Token = "token";
    // 10:00 giờ Việt Nam ngày 02/12/2026, đang trong ca sáng (05:00-13:00).
    private static readonly DateTime Now = new(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 2);

    private sealed class FixedClock(DateTime utcNow) : TimeProvider
    {
        public DateTime Current { get; set; } = utcNow;
        public override DateTimeOffset GetUtcNow() => new(Current, TimeSpan.Zero);
    }

    private sealed class Fixture : IDisposable
    {
        public OperationsDbContext Db { get; } = new(new DbContextOptionsBuilder<OperationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        public Mock<ICoreStaffAccessClient> Core { get; } = new();
        public FixedClock Clock { get; } = new(Now);
        public ParkingShiftService Service { get; }

        public Fixture(bool managerAssigned = true, bool staffActive = true)
        {
            Core.Setup(c => c.IsCallerAssignedToLotAsync(Token, LotId, It.IsAny<CancellationToken>())).ReturnsAsync(managerAssigned);
            Core.Setup(c => c.IsActiveStaffAtLotAsync(Token, LotId, It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync(staffActive);
            Core.Setup(c => c.GetActiveStaffAtLotAsync(Token, LotId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StaffOptionDto> { new(7, "Nguyễn Văn A"), new(8, "Trần Thị B") });
            Service = new ParkingShiftService(Db, Core.Object, Clock);
        }

        public async Task<ParkingShift> AddShiftAsync(DateOnly date, string code, string status = ParkingShiftStatuses.Planned, params long[] staffIds)
        {
            var (start, end) = code switch
            {
                ParkingShiftCodes.Morning => (Utc(date, 5), Utc(date, 13)),
                ParkingShiftCodes.Afternoon => (Utc(date, 13), Utc(date, 21)),
                _ => (Utc(date, 21), Utc(date.AddDays(1), 5)),
            };
            var shift = new ParkingShift
            {
                Id = Guid.NewGuid(), LotId = LotId, BusinessDate = date, Code = code, StartsAtUtc = start, EndsAtUtc = end,
                Status = status, CreatedByManagerId = 1, CreatedAtUtc = Now, Version = 1,
            };
            foreach (var id in staffIds)
                shift.Assignments.Add(new ShiftAssignment { Id = Guid.NewGuid(), ShiftId = shift.Id, StaffId = id, DutyCode = ParkingShiftDuties.Gate, AssignedByManagerId = 1, AssignedAtUtc = Now });
            Db.ParkingShifts.Add(shift);
            await Db.SaveChangesAsync();
            return shift;
        }

        // Giờ Việt Nam (UTC+7) -> UTC.
        private static DateTime Utc(DateOnly date, int vnHour) => DateTime.SpecifyKind(date.ToDateTime(new TimeOnly(vnHour, 0)).AddHours(-7), DateTimeKind.Utc);

        public void Dispose() => Db.Dispose();
    }

    private static CreateShiftRequest Create(DateOnly date, string code) => new() { LotId = LotId, BusinessDate = date, ShiftCode = code };
    private static AssignStaffToShiftRequest Assign(long staffId, string duty = ParkingShiftDuties.Gate, string note = "Phân công trực ca") => new() { StaffId = staffId, DutyCode = duty, Note = note };

    [Fact]
    public async Task AssignAsync_EmptyNote_Returns400()
    {
        using var f = new Fixture();
        var created = await f.Service.CreateAsync(Create(Today, ParkingShiftCodes.Afternoon), 1, Token, CancellationToken.None);
        var result = await f.Service.AssignAsync(created.Data!.Id, Assign(10, ParkingShiftDuties.Gate, "   "), 1, Token, CancellationToken.None);
        Assert.False(result.Success);
        Assert.Equal(400, result.StatusCode);
    }

    // ---- Tạo ca ----

    [Fact]
    public async Task CreateAsync_ManagerNotAssignedToLot_Returns403()
    {
        using var f = new Fixture(managerAssigned: false);
        var result = await f.Service.CreateAsync(Create(Today, ParkingShiftCodes.Afternoon), 1, Token, CancellationToken.None);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task CreateAsync_FutureShift_CreatesPlannedShift()
    {
        using var f = new Fixture();
        var result = await f.Service.CreateAsync(Create(Today, ParkingShiftCodes.Afternoon), 1, Token, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(ParkingShiftStatuses.Planned, result.Data!.Status);
        Assert.Equal(ParkingShiftCodes.Afternoon, result.Data.Code);
        Assert.Single(await f.Db.ParkingShifts.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_ShiftInProgressWindow_IsAllowed()
    {
        using var f = new Fixture();
        // 10:00 đang nằm trong ca sáng, ca này chưa kết thúc nên vẫn được tạo.
        var result = await f.Service.CreateAsync(Create(Today, ParkingShiftCodes.Morning), 1, Token, CancellationToken.None);
        Assert.True(result.Success);
    }

    [Fact]
    public async Task CreateAsync_PastShift_Returns409()
    {
        using var f = new Fixture();
        var result = await f.Service.CreateAsync(Create(Today.AddDays(-1), ParkingShiftCodes.Afternoon), 1, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
        Assert.Empty(await f.Db.ParkingShifts.ToListAsync());
    }

    [Fact]
    public async Task CreateAsync_YesterdayNightShiftStillRunning_IsAllowed()
    {
        using var f = new Fixture();
        f.Clock.Current = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc); // 03:00 sáng 02/12 giờ VN, ca đêm 01/12 đang chạy
        var result = await f.Service.CreateAsync(Create(Today.AddDays(-1), ParkingShiftCodes.Night), 1, Token, CancellationToken.None);
        Assert.True(result.Success);
    }

    // ---- Phân công ----

    [Fact]
    public async Task AssignAsync_PastPlannedShift_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today.AddDays(-1), ParkingShiftCodes.Afternoon);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7), 1, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
        Assert.Empty((await f.Db.ParkingShifts.Include(x => x.Assignments).SingleAsync()).Assignments);
    }

    [Theory]
    [InlineData(ParkingShiftStatuses.Completed)]
    public async Task AssignAsync_ShiftNotPlanned_Returns409(string status)
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, status);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7), 1, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
    }

    [Theory]
    [InlineData(ParkingShiftDuties.Gate)]
    [InlineData(ParkingShiftDuties.SlotVerifier)]
    [InlineData(ParkingShiftDuties.Both)]
    public async Task AssignAsync_AcceptsAllThreeDuties(string duty)
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7, duty), 1, Token, CancellationToken.None);
        Assert.True(result.Success);
        Assert.Equal(duty, result.Data!.Assignments.Single().DutyCode);
    }

    [Fact]
    public async Task AssignAsync_InvalidDuty_Returns400()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7, "CASHIER"), 1, Token, CancellationToken.None);
        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task AssignAsync_DuplicateStaff_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7), 1, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
    }

    [Fact]
    public async Task AssignAsync_StaffNotActiveAtLot_Returns400()
    {
        using var f = new Fixture(staffActive: false);
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7), 1, Token, CancellationToken.None);
        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task AssignAsync_ManagerOfAnotherLot_Returns403()
    {
        using var f = new Fixture(managerAssigned: false);
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7), 1, Token, CancellationToken.None);
        Assert.Equal(403, result.StatusCode);
    }

    // ---- Gỡ phân công ----

    [Fact]
    public async Task RemoveAssignmentAsync_PlannedShift_RemovesStaff()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7, 8);
        var result = await f.Service.RemoveAssignmentAsync(shift.Id, 7, 1, null, Token, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal([8L], result.Data!.Assignments.Select(x => x.StaffId));
        Assert.Single(await f.Db.ShiftAssignments.ToListAsync());
    }

    [Fact]
    public async Task RemoveAssignmentAsync_InProgressShiftLastStaff_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.InProgress, 7);
        var result = await f.Service.RemoveAssignmentAsync(shift.Id, 7, 1, "Nghỉ đột xuất", Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
    }

    [Fact]
    public async Task RemoveAssignmentAsync_InProgressShiftWithOthers_RemovesUnclockedStaff()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.InProgress, 7, 8);
        var result = await f.Service.RemoveAssignmentAsync(shift.Id, 7, 1, "Nghỉ đột xuất", Token, CancellationToken.None);
        Assert.Equal(200, result.StatusCode);
    }

    [Fact]
    public async Task RemoveAssignmentAsync_ClockedInWithoutReason_Returns400()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.InProgress, 7, 8);
        shift.Assignments.First(a => a.StaffId == 7).Status = ShiftAssignmentStatuses.ClockedIn;
        await f.Db.SaveChangesAsync();
        var result = await f.Service.RemoveAssignmentAsync(shift.Id, 7, 1, " ", Token, CancellationToken.None);
        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task RemoveAssignmentAsync_ClockedInWithReason_KeepsRowAsRemovedAndAllowsReplacement()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.InProgress, 7, 8);
        shift.Assignments.First(a => a.StaffId == 7).Status = ShiftAssignmentStatuses.ClockedIn;
        await f.Db.SaveChangesAsync();
        var removed = await f.Service.RemoveAssignmentAsync(shift.Id, 7, 1, "Ốm giữa ca", Token, CancellationToken.None);
        Assert.Equal(200, removed.StatusCode);
        Assert.DoesNotContain(removed.Data!.Assignments, a => a.StaffId == 7);
        var row = f.Db.ShiftAssignments.Single(a => a.ShiftId == shift.Id && a.StaffId == 7);
        Assert.Equal(ShiftAssignmentStatuses.Removed, row.Status);
        Assert.Equal("Ốm giữa ca", row.RemovalReason);
        Assert.Equal(200, (await f.Service.AssignAsync(shift.Id, Assign(9), 1, Token, CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task RemoveAssignmentAsync_ClockedOutStaff_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.InProgress, 7, 8);
        shift.Assignments.First(a => a.StaffId == 7).Status = ShiftAssignmentStatuses.PendingReconciliation;
        await f.Db.SaveChangesAsync();
        var result = await f.Service.RemoveAssignmentAsync(shift.Id, 7, 1, "Nhầm", Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
    }

    [Fact]
    public async Task AssignAsync_StaffInOverlappingShiftAtAnotherLot_Returns409()
    {
        using var f = new Fixture();
        var other = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7);
        other.LotId = 2;
        await f.Db.SaveChangesAsync();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon);
        var result = await f.Service.AssignAsync(shift.Id, Assign(7), 1, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
        Assert.Contains("trùng khung giờ", result.Message);
    }

    [Fact]
    public async Task RemoveAssignmentAsync_UnknownStaff_Returns404()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7);
        var result = await f.Service.RemoveAssignmentAsync(shift.Id, 99, 1, null, Token, CancellationToken.None);
        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public async Task RemoveAssignmentAsync_ManagerOfAnotherLot_Returns403()
    {
        using var f = new Fixture(managerAssigned: false);
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7);
        var result = await f.Service.RemoveAssignmentAsync(shift.Id, 7, 1, null, Token, CancellationToken.None);
        Assert.Equal(403, result.StatusCode);
    }

    // ---- Bắt đầu / chốt ca ----

    [Fact]
    public async Task StartAsync_NonExistentShift_Returns404()
    {
        using var f = new Fixture();
        var result = await f.Service.StartAsync(Guid.NewGuid(), Token, CancellationToken.None);
        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public async Task StartAsync_ShiftNotInPlannedStatus_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.InProgress, 7);
        var result = await f.Service.StartAsync(shift.Id, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
    }

    [Fact]
    public async Task StartAsync_NoStaff_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning);
        var result = await f.Service.StartAsync(shift.Id, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
    }

    [Fact]
    public async Task StartAsync_BeforeShiftStarts_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7); // 13:00, đang là 10:00
        var result = await f.Service.StartAsync(shift.Id, Token, CancellationToken.None);

        Assert.Equal(409, result.StatusCode);
        Assert.Contains("Chưa đến giờ", result.Message);
        Assert.Equal(ParkingShiftStatuses.Planned, (await f.Db.ParkingShifts.SingleAsync()).Status);
    }

    [Fact]
    public async Task StartAsync_AfterShiftEnds_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today.AddDays(-1), ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7);
        var result = await f.Service.StartAsync(shift.Id, Token, CancellationToken.None);

        Assert.Equal(409, result.StatusCode);
        Assert.Contains("đã kết thúc", result.Message);
    }

    [Fact]
    public async Task StartAsync_InsideWindow_StartsShift()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.Planned, 7);
        var result = await f.Service.StartAsync(shift.Id, Token, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(ParkingShiftStatuses.InProgress, result.Data!.Status);
        Assert.Equal(Now, result.Data.StartedAtUtc);
    }

    [Fact]
    public async Task StartAsync_ManagerOfAnotherLot_Returns403()
    {
        using var f = new Fixture(managerAssigned: false);
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.Planned, 7);
        var result = await f.Service.StartAsync(shift.Id, Token, CancellationToken.None);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task CompleteAsync_ShiftNotStarted_Returns409()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.Planned, 7);
        var result = await f.Service.CompleteAsync(shift.Id, Token, CancellationToken.None);
        Assert.Equal(409, result.StatusCode);
    }

    [Fact]
    public async Task CompleteAsync_InProgressShift_CompletesAndLocksRoster()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Morning, ParkingShiftStatuses.InProgress, 7);
        var done = await f.Service.CompleteAsync(shift.Id, Token, CancellationToken.None);
        var assign = await f.Service.AssignAsync(shift.Id, Assign(8), 1, Token, CancellationToken.None);

        Assert.True(done.Success);
        Assert.Equal(ParkingShiftStatuses.Completed, done.Data!.Status);
        Assert.Equal(409, assign.StatusCode);
    }

    // ---- Workspace ----

    [Fact]
    public async Task LoadManagerWorkspaceAsync_ManagerOfAnotherLot_Throws()
    {
        using var f = new Fixture(managerAssigned: false);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            f.Service.LoadManagerWorkspaceAsync(LotId, null, null, Token, CancellationToken.None));
    }

    [Fact]
    public async Task LoadManagerWorkspaceAsync_FiltersByWeekAndKeepsOtherLotsOut()
    {
        using var f = new Fixture();
        await f.AddShiftAsync(Today, ParkingShiftCodes.Morning);                        // trong tuần 30/11-06/12
        await f.AddShiftAsync(Today.AddDays(-9), ParkingShiftCodes.Morning);            // tuần trước
        await f.AddShiftAsync(Today.AddDays(8), ParkingShiftCodes.Morning);             // tuần sau
        f.Db.ParkingShifts.Add(new ParkingShift { Id = Guid.NewGuid(), LotId = 99, BusinessDate = Today, Code = ParkingShiftCodes.Night,
            StartsAtUtc = Now, EndsAtUtc = Now.AddHours(8), Status = ParkingShiftStatuses.Planned, CreatedByManagerId = 1, CreatedAtUtc = Now, Version = 1 });
        await f.Db.SaveChangesAsync();

        var result = await f.Service.LoadManagerWorkspaceAsync(LotId, new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6), Token, CancellationToken.None);

        var shift = Assert.Single(result.Shifts);
        Assert.Equal(Today, shift.BusinessDate);
        Assert.Equal(LotId, shift.LotId);
    }

    [Fact]
    public async Task LoadManagerWorkspaceAsync_WeekRange_IsNotLimitedTo100Shifts()
    {
        using var f = new Fixture();
        for (var i = 0; i < 40; i++) // 40 ngày x 3 ca = 120 ca
            foreach (var code in new[] { ParkingShiftCodes.Morning, ParkingShiftCodes.Afternoon, ParkingShiftCodes.Night })
                f.Db.ParkingShifts.Add(new ParkingShift { Id = Guid.NewGuid(), LotId = LotId, BusinessDate = Today.AddDays(i), Code = code,
                    StartsAtUtc = Now, EndsAtUtc = Now.AddHours(8), Status = ParkingShiftStatuses.Planned, CreatedByManagerId = 1, CreatedAtUtc = Now, Version = 1 });
        await f.Db.SaveChangesAsync();

        var result = await f.Service.LoadManagerWorkspaceAsync(LotId, Today, Today.AddDays(39), Token, CancellationToken.None);
        Assert.Equal(120, result.Shifts.Count);
    }

    [Fact]
    public async Task LoadManagerWorkspaceAsync_ShowsStaffNamesAndAllDuties()
    {
        using var f = new Fixture();
        var shift = await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 7);
        await f.Service.AssignAsync(shift.Id, Assign(8, ParkingShiftDuties.Both), 1, Token, CancellationToken.None);

        var result = await f.Service.LoadManagerWorkspaceAsync(LotId, Today, Today, Token, CancellationToken.None);

        var assignments = result.Shifts.Single().Assignments;
        Assert.Equal("Nguyễn Văn A", assignments.Single(x => x.StaffId == 7).StaffName);
        var both = assignments.Single(x => x.StaffId == 8);
        Assert.Equal("Trần Thị B", both.StaffName);
        Assert.Equal(ParkingShiftDuties.Both, both.DutyCode);
    }

    [Fact]
    public async Task LoadManagerWorkspaceAsync_StaffNoLongerInRoster_HasNullName()
    {
        using var f = new Fixture();
        await f.AddShiftAsync(Today, ParkingShiftCodes.Afternoon, ParkingShiftStatuses.Planned, 55);
        var result = await f.Service.LoadManagerWorkspaceAsync(LotId, Today, Today, Token, CancellationToken.None);
        Assert.Null(result.Shifts.Single().Assignments.Single().StaffName);
    }

    [Theory]
    [InlineData("2026-12-06", "2026-11-30")]   // from sau to
    [InlineData("2026-01-01", "2026-12-31")]   // quá 62 ngày
    public async Task LoadManagerWorkspaceAsync_InvalidRange_Throws(string from, string to)
    {
        using var f = new Fixture();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            f.Service.LoadManagerWorkspaceAsync(LotId, DateOnly.Parse(from), DateOnly.Parse(to), Token, CancellationToken.None));
    }

    [Fact]
    public async Task LoadManagerWorkspaceAsync_OnlyOneBoundary_Throws()
    {
        using var f = new Fixture();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            f.Service.LoadManagerWorkspaceAsync(LotId, Today, null, Token, CancellationToken.None));
    }
}

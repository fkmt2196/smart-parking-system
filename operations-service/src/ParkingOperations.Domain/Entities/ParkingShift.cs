namespace ParkingOperations.Domain.Entities;

public static class ParkingShiftCodes
{
    public const string Morning = "MORNING";       // 05:00–13:00
    public const string Afternoon = "AFTERNOON";   // 13:00–21:00
    public const string Night = "NIGHT";           // 21:00–05:00

    public static bool IsValid(string? value) => value is Morning or Afternoon or Night;

    public static bool IsNext(string from, string to) =>
        (from, to) is (Morning, Afternoon) or (Afternoon, Night) or (Night, Morning);
}

public static class ParkingShiftStatuses
{
    public const string Planned = "PLANNED";
    public const string InProgress = "IN_PROGRESS";
    public const string Completed = "COMPLETED";
}

public static class ParkingShiftDuties
{
    public const string Gate = "GATE";
    public const string SlotVerifier = "SLOT_VERIFIER";
    public const string Both = "BOTH";

    public static bool IsValid(string? value) => value is Gate or SlotVerifier or Both;
}

public static class ShiftAssignmentStatuses
{
    public const string Assigned = "ASSIGNED";
    public const string ClockedIn = "CLOCKED_IN";
    // Staff đã Clock-out, chờ Manager đối soát.
    public const string PendingReconciliation = "PENDING_RECONCILIATION";
    public const string Verified = "VERIFIED";
    // Manager gỡ khỏi ca sau khi đã Clock-in: giữ lại dòng để có giờ làm và lý do.
    public const string Removed = "REMOVED";
}

public sealed class ParkingShift
{
    public Guid Id { get; set; }
    public int LotId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public string Code { get; set; } = string.Empty;
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public string Status { get; set; } = ParkingShiftStatuses.Planned;
    public long CreatedByManagerId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public int Version { get; set; }
    public ICollection<ShiftAssignment> Assignments { get; set; } = new List<ShiftAssignment>();
}

public sealed class ShiftAssignment
{
    public Guid Id { get; set; }
    public Guid ShiftId { get; set; }
    public ParkingShift Shift { get; set; } = null!;
    public long StaffId { get; set; }
    public string DutyCode { get; set; } = ParkingShiftDuties.Gate;
    public long AssignedByManagerId { get; set; }
    public DateTime AssignedAtUtc { get; set; }
    public string Status { get; set; } = ShiftAssignmentStatuses.Assigned;
    public DateTime? ClockInAtUtc { get; set; }
    public DateTime? ClockOutAtUtc { get; set; }
    // Tiền hệ thống tính cho ca (giai đoạn đối soát điền sau) và tiền Staff bàn giao lúc Clock-out.
    public decimal? SystemCashAmount { get; set; }
    public decimal? HandoverCashAmount { get; set; }
    public decimal? AdjustmentAmount { get; set; }
    public string? AdjustmentNote { get; set; }
    public long? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? RemovalReason { get; set; }
    public DateTime? RemovedAtUtc { get; set; }
    public long? RemovedBy { get; set; }
    public string? AssignmentNote { get; set; }
    public int Version { get; set; } = 1;
}

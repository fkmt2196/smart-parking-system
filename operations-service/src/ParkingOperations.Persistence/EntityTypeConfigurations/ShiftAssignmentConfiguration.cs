using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingOperations.Domain.Entities;

namespace ParkingOperations.Persistence.EntityTypeConfigurations;

public sealed class ShiftAssignmentConfiguration : IEntityTypeConfiguration<ShiftAssignment>
{
    public void Configure(EntityTypeBuilder<ShiftAssignment> entity)
    {
        entity.ToTable("shift_assignments");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(x => x.ShiftId).HasColumnName("shift_id").IsRequired();
        entity.Property(x => x.StaffId).HasColumnName("staff_id").IsRequired();
        entity.Property(x => x.DutyCode).HasColumnName("duty_code").HasMaxLength(32).IsRequired();
        entity.Property(x => x.AssignedByManagerId).HasColumnName("assigned_by_manager_id").IsRequired();
        entity.Property(x => x.AssignedAtUtc).HasColumnName("assigned_at_utc").HasColumnType("timestamp with time zone").IsRequired();
        entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(32).HasDefaultValue(ShiftAssignmentStatuses.Assigned).IsRequired();
        entity.Property(x => x.ClockInAtUtc).HasColumnName("clock_in_at_utc").HasColumnType("timestamp with time zone");
        entity.Property(x => x.ClockOutAtUtc).HasColumnName("clock_out_at_utc").HasColumnType("timestamp with time zone");
        entity.Property(x => x.SystemCashAmount).HasColumnName("system_cash_amount").HasPrecision(14, 2);
        entity.Property(x => x.HandoverCashAmount).HasColumnName("handover_cash_amount").HasPrecision(14, 2);
        entity.Property(x => x.AdjustmentAmount).HasColumnName("adjustment_amount").HasPrecision(14, 2);
        entity.Property(x => x.AdjustmentNote).HasColumnName("adjustment_note").HasMaxLength(500);
        entity.Property(x => x.VerifiedBy).HasColumnName("verified_by");
        entity.Property(x => x.VerifiedAt).HasColumnName("verified_at").HasColumnType("timestamp with time zone");
        entity.Property(x => x.RemovalReason).HasColumnName("removal_reason").HasMaxLength(500);
        entity.Property(x => x.RemovedAtUtc).HasColumnName("removed_at_utc").HasColumnType("timestamp with time zone");
        entity.Property(x => x.RemovedBy).HasColumnName("removed_by");
        entity.Property(x => x.AssignmentNote).HasColumnName("assignment_note").HasMaxLength(500);
        entity.Property(x => x.Version).HasColumnName("version").HasDefaultValue(1).IsConcurrencyToken();
        entity.HasIndex(x => x.StaffId).HasDatabaseName("ix_shift_assignments_staff");
        entity.HasIndex(x => new { x.ShiftId, x.StaffId }).IsUnique().HasDatabaseName("ux_shift_assignments_shift_staff");
    }
}

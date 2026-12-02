using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParkingOperations.Persistence.Data;

#nullable disable

namespace ParkingOperations.Persistence.Migrations;

[DbContext(typeof(OperationsDbContext))]
[Migration("20261202120000_AddShiftAssignmentClocking")]
public sealed class AddShiftAssignmentClocking : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "status", schema: "operations", table: "shift_assignments",
            type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "ASSIGNED");
        migrationBuilder.AddColumn<DateTime>(name: "clock_in_at_utc", schema: "operations", table: "shift_assignments",
            type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "clock_out_at_utc", schema: "operations", table: "shift_assignments",
            type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "system_cash_amount", schema: "operations", table: "shift_assignments",
            type: "numeric(14,2)", precision: 14, scale: 2, nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "handover_cash_amount", schema: "operations", table: "shift_assignments",
            type: "numeric(14,2)", precision: 14, scale: 2, nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "adjustment_amount", schema: "operations", table: "shift_assignments",
            type: "numeric(14,2)", precision: 14, scale: 2, nullable: true);
        migrationBuilder.AddColumn<string>(name: "adjustment_note", schema: "operations", table: "shift_assignments",
            type: "character varying(500)", maxLength: 500, nullable: true);
        migrationBuilder.AddColumn<long>(name: "verified_by", schema: "operations", table: "shift_assignments",
            type: "bigint", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "verified_at", schema: "operations", table: "shift_assignments",
            type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<int>(name: "version", schema: "operations", table: "shift_assignments",
            type: "integer", nullable: false, defaultValue: 1);
        migrationBuilder.CreateIndex(name: "ix_shift_assignments_staff", schema: "operations", table: "shift_assignments", column: "staff_id");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "ix_shift_assignments_staff", schema: "operations", table: "shift_assignments");
        foreach (var column in new[] { "status", "clock_in_at_utc", "clock_out_at_utc", "system_cash_amount", "handover_cash_amount",
                     "adjustment_amount", "adjustment_note", "verified_by", "verified_at", "version" })
            migrationBuilder.DropColumn(name: column, schema: "operations", table: "shift_assignments");
    }
}

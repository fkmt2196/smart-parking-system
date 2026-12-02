using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParkingOperations.Persistence.Data;

#nullable disable

namespace ParkingOperations.Persistence.Migrations;

// Idempotent on purpose: the shared Neon database may already have some of these columns from a manually applied script.
[DbContext(typeof(OperationsDbContext))]
[Migration("20261202120000_AddShiftAssignmentClocking")]
public sealed class AddShiftAssignmentClocking : Migration
{
    private static readonly (string Name, string Definition)[] Columns =
    [
        ("status", "character varying(32) NOT NULL DEFAULT 'ASSIGNED'"),
        ("clock_in_at_utc", "timestamp with time zone NULL"),
        ("clock_out_at_utc", "timestamp with time zone NULL"),
        ("system_cash_amount", "numeric(14,2) NULL"),
        ("handover_cash_amount", "numeric(14,2) NULL"),
        ("adjustment_amount", "numeric(14,2) NULL"),
        ("adjustment_note", "character varying(500) NULL"),
        ("verified_by", "bigint NULL"),
        ("verified_at", "timestamp with time zone NULL"),
        ("version", "integer NOT NULL DEFAULT 1"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (name, definition) in Columns)
            migrationBuilder.Sql($"ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS {name} {definition};");
        migrationBuilder.Sql("CREATE INDEX IF NOT EXISTS ix_shift_assignments_staff ON operations.shift_assignments (staff_id);");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX IF EXISTS operations.ix_shift_assignments_staff;");
        foreach (var (name, _) in Columns)
            migrationBuilder.Sql($"ALTER TABLE operations.shift_assignments DROP COLUMN IF EXISTS {name};");
    }
}

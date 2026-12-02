using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParkingOperations.Persistence.Data;

#nullable disable

namespace ParkingOperations.Persistence.Migrations;

// Idempotent like the clocking migration: the shared database may already have these columns.
[DbContext(typeof(OperationsDbContext))]
[Migration("20261203090000_AddShiftAssignmentRemoval")]
public sealed class AddShiftAssignmentRemoval : Migration
{
    private static readonly (string Name, string Definition)[] Columns =
    [
        ("removal_reason", "character varying(500) NULL"),
        ("removed_at_utc", "timestamp with time zone NULL"),
        ("removed_by", "bigint NULL"),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (name, definition) in Columns)
            migrationBuilder.Sql($"ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS {name} {definition};");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (name, _) in Columns)
            migrationBuilder.Sql($"ALTER TABLE operations.shift_assignments DROP COLUMN IF EXISTS {name};");
    }
}

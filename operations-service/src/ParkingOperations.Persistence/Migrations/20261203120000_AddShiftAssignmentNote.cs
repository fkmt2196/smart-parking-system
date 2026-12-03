using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParkingOperations.Persistence.Data;

#nullable disable

namespace ParkingOperations.Persistence.Migrations;

[DbContext(typeof(OperationsDbContext))]
[Migration("20261203120000_AddShiftAssignmentNote")]
public sealed class AddShiftAssignmentNote : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE operations.shift_assignments ADD COLUMN IF NOT EXISTS assignment_note character varying(500) NULL;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE operations.shift_assignments DROP COLUMN IF EXISTS assignment_note;");
    }
}

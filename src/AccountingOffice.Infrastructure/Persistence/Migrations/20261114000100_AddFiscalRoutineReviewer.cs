using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261114000100_AddFiscalRoutineReviewer")]
public sealed class AddFiscalRoutineReviewer : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines
            ADD COLUMN "ReviewerId" uuid REFERENCES team_members("Id") ON DELETE RESTRICT;
        CREATE INDEX "IX_fiscal_routines_ReviewerId" ON fiscal_routines ("ReviewerId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines DROP COLUMN "ReviewerId";
        """);
}


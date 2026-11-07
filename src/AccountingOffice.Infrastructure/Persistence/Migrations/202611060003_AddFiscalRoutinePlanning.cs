using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611060003_AddFiscalRoutinePlanning")]
public sealed class AddFiscalRoutinePlanning : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines
            ADD COLUMN "DueDate" date,
            ADD COLUMN "AssigneeId" uuid REFERENCES team_members("Id") ON DELETE RESTRICT;
        CREATE INDEX "IX_fiscal_routines_AssigneeId" ON fiscal_routines ("AssigneeId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines DROP COLUMN "AssigneeId", DROP COLUMN "DueDate";
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611120001_AddFiscalDelayJustifications")]
public sealed class AddFiscalDelayJustifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fiscal_delay_justifications (
            "Id" uuid PRIMARY KEY,
            "RoutineId" uuid NOT NULL REFERENCES fiscal_routines("Id") ON DELETE RESTRICT,
            "RecordedById" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "Reason" varchar(1000) NOT NULL,
            "DueDate" date NOT NULL,
            "RecordedAt" timestamp with time zone NOT NULL
        );
        CREATE INDEX "IX_fiscal_delay_justifications_RoutineId_RecordedAt_Id"
            ON fiscal_delay_justifications ("RoutineId", "RecordedAt", "Id");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("fiscal_delay_justifications");
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611060002_AddFiscalRoutines")]
public sealed class AddFiscalRoutines : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fiscal_routines (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL REFERENCES offices("Id") ON DELETE RESTRICT,
            "ClientId" uuid NOT NULL REFERENCES clients("Id") ON DELETE RESTRICT,
            "Period" date NOT NULL CHECK (EXTRACT(DAY FROM "Period") = 1),
            "CompletedSteps" integer NOT NULL CHECK ("CompletedSteps" BETWEEN 0 AND 3),
            UNIQUE ("OfficeId", "ClientId", "Period")
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("fiscal_routines");
}

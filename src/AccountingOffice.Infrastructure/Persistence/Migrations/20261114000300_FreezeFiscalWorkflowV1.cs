using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261114000300_FreezeFiscalWorkflowV1")]
public sealed class FreezeFiscalWorkflowV1 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines
            ADD COLUMN "WorkflowVersion" integer NOT NULL DEFAULT 1,
            ADD COLUMN "TotalSteps" integer NOT NULL DEFAULT 3,
            ADD COLUMN "StepOrder" integer[] NOT NULL DEFAULT ARRAY[0, 1, 2],
            ADD CONSTRAINT "CK_fiscal_routines_workflow_v1"
                CHECK ("WorkflowVersion" = 1 AND "TotalSteps" = 3 AND "StepOrder" = ARRAY[0, 1, 2]);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines
            DROP CONSTRAINT "CK_fiscal_routines_workflow_v1",
            DROP COLUMN "WorkflowVersion",
            DROP COLUMN "TotalSteps",
            DROP COLUMN "StepOrder";
        """);
}

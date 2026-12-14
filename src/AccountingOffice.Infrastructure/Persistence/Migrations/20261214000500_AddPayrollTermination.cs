using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261214000500_AddPayrollTermination")]
public sealed class AddPayrollTermination : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_employments
            ADD COLUMN "TerminationDate" date NULL,
            ADD COLUMN "TerminationRecordedById" uuid NULL,
            ADD COLUMN "TerminationRecordedAt" timestamptz NULL,
            ADD COLUMN "TerminationReference" varchar(120) NULL,
            ADD CONSTRAINT "FK_payroll_employments_termination_actor"
                FOREIGN KEY ("TerminationRecordedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_payroll_employments_termination" CHECK (
                ("TerminationDate" IS NULL AND "TerminationRecordedById" IS NULL AND "TerminationRecordedAt" IS NULL
                    AND "TerminationReference" IS NULL)
                OR ("TerminationDate" IS NOT NULL AND "TerminationDate" >= "ExpectedStartDate" AND "ExternalStatus" = 'Accepted'
                    AND "TerminationRecordedById" IS NOT NULL AND "TerminationRecordedAt" IS NOT NULL
                    AND ("TerminationReference" IS NULL OR length(btrim("TerminationReference")) > 0)));
        CREATE INDEX "IX_payroll_employments_TerminationRecordedById" ON payroll_employments ("TerminationRecordedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_employments IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_employments WHERE "TerminationDate" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve os desligamentos registrados; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE payroll_employments
            DROP CONSTRAINT "CK_payroll_employments_termination",
            DROP CONSTRAINT "FK_payroll_employments_termination_actor",
            DROP COLUMN "TerminationReference",
            DROP COLUMN "TerminationRecordedAt",
            DROP COLUMN "TerminationRecordedById",
            DROP COLUMN "TerminationDate";
        """);
}

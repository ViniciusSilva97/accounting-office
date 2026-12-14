using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261213000100_AddPayrollJobChangeConfirmation")]
public sealed class AddPayrollJobChangeConfirmation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_job_changes
            ADD COLUMN "ConfirmedAt" timestamptz NULL,
            ADD COLUMN "ConfirmedById" uuid NULL,
            ADD COLUMN "ConfirmationReference" varchar(120) NULL,
            ADD CONSTRAINT "FK_payroll_job_changes_confirmed_by"
                FOREIGN KEY ("ConfirmedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_payroll_job_changes_confirmation" CHECK (
                ("ConfirmedAt" IS NULL AND "ConfirmedById" IS NULL AND "ConfirmationReference" IS NULL)
                OR ("ConfirmedAt" IS NOT NULL AND "ConfirmedById" IS NOT NULL
                    AND "CancelledAt" IS NULL
                    AND ("ConfirmationReference" IS NULL OR length(btrim("ConfirmationReference")) > 0)));
        CREATE INDEX "IX_payroll_job_changes_ConfirmedById" ON payroll_job_changes ("ConfirmedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_job_changes IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_job_changes WHERE "ConfirmedAt" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve as confirmações de alterações de cargo; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE payroll_job_changes
            DROP CONSTRAINT "CK_payroll_job_changes_confirmation",
            DROP CONSTRAINT "FK_payroll_job_changes_confirmed_by",
            DROP COLUMN "ConfirmationReference",
            DROP COLUMN "ConfirmedById",
            DROP COLUMN "ConfirmedAt";
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261206000300_AddPayrollJobChangeCancellation")]
public sealed class AddPayrollJobChangeCancellation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_job_changes
            ADD COLUMN "Revision" integer NOT NULL DEFAULT 1,
            ADD COLUMN "CancelledAt" timestamptz NULL,
            ADD COLUMN "CancelledById" uuid NULL,
            ADD COLUMN "CancellationReason" varchar(300) NULL,
            DROP CONSTRAINT "PK_payroll_job_changes";
        ALTER TABLE payroll_job_changes
            ADD CONSTRAINT "PK_payroll_job_changes"
                PRIMARY KEY ("ClientId", "EmploymentRequestId", "EffectiveDate", "Revision"),
            ADD CONSTRAINT "FK_payroll_job_changes_cancelled_by"
                FOREIGN KEY ("CancelledById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_payroll_job_changes_revision" CHECK ("Revision" > 0 AND (
                ("CancelledAt" IS NULL AND "CancelledById" IS NULL AND "CancellationReason" IS NULL)
                OR ("CancelledAt" IS NOT NULL AND "CancelledById" IS NOT NULL
                    AND "CancellationReason" IS NOT NULL AND length(btrim("CancellationReason")) > 0)));
        CREATE UNIQUE INDEX "IX_payroll_job_changes_active_date"
            ON payroll_job_changes ("ClientId", "EmploymentRequestId", "EffectiveDate") WHERE "CancelledAt" IS NULL;
        CREATE INDEX "IX_payroll_job_changes_CancelledById" ON payroll_job_changes ("CancelledById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_job_changes IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_job_changes WHERE "Revision" > 1 OR "CancelledAt" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve as previsões canceladas e suas revisões; use correção aditiva.';
            END IF;
        END $$;
        DROP INDEX "IX_payroll_job_changes_active_date";
        ALTER TABLE payroll_job_changes
            DROP CONSTRAINT "PK_payroll_job_changes",
            DROP CONSTRAINT "CK_payroll_job_changes_revision",
            DROP COLUMN "Revision",
            DROP COLUMN "CancelledAt",
            DROP COLUMN "CancelledById",
            DROP COLUMN "CancellationReason",
            ADD CONSTRAINT "PK_payroll_job_changes" PRIMARY KEY ("ClientId", "EmploymentRequestId", "EffectiveDate");
        """);
}

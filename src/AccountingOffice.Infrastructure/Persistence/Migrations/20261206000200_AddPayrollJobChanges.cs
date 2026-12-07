using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261206000200_AddPayrollJobChanges")]
public sealed class AddPayrollJobChanges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_employments ADD CONSTRAINT "AK_payroll_employments_ClientId_RequestId"
            UNIQUE ("ClientId", "RequestId");
        CREATE TABLE payroll_job_changes (
            "ClientId" uuid NOT NULL,
            "EmploymentRequestId" uuid NOT NULL,
            "EffectiveDate" date NOT NULL,
            "JobTitle" varchar(150) NOT NULL,
            "RecordedById" uuid NOT NULL,
            "RecordedAt" timestamptz NOT NULL,
            CONSTRAINT "PK_payroll_job_changes" PRIMARY KEY ("ClientId", "EmploymentRequestId", "EffectiveDate"),
            CONSTRAINT "FK_payroll_job_changes_employment" FOREIGN KEY ("ClientId", "EmploymentRequestId")
                REFERENCES payroll_employments ("ClientId", "RequestId") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_job_changes_actor" FOREIGN KEY ("RecordedById") REFERENCES team_members ("Id") ON DELETE RESTRICT
        );
        CREATE INDEX "IX_payroll_job_changes_RecordedById" ON payroll_job_changes ("RecordedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_job_changes IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_job_changes) THEN
                RAISE EXCEPTION 'Preserve as alterações de cargo planejadas; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE payroll_job_changes;
        ALTER TABLE payroll_employments DROP CONSTRAINT "AK_payroll_employments_ClientId_RequestId";
        """);
}

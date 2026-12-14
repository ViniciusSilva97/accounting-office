using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261213000200_AddPayrollVacations")]
public sealed class AddPayrollVacations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE payroll_vacations (
            "Id" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "EmploymentRequestId" uuid NOT NULL,
            "StartDate" date NOT NULL,
            "EndDate" date NOT NULL,
            "RecordedById" uuid NOT NULL,
            "RecordedAt" timestamptz NOT NULL,
            "CancelledById" uuid NULL,
            "CancelledAt" timestamptz NULL,
            "CancellationReason" varchar(300) NULL,
            CONSTRAINT "PK_payroll_vacations" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_payroll_vacations_employment"
                FOREIGN KEY ("ClientId", "EmploymentRequestId")
                REFERENCES payroll_employments ("ClientId", "RequestId") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_vacations_actor"
                FOREIGN KEY ("RecordedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_vacations_cancelled_by"
                FOREIGN KEY ("CancelledById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_payroll_vacations_dates" CHECK ("EndDate" >= "StartDate"),
            CONSTRAINT "CK_payroll_vacations_cancellation" CHECK (
                ("CancelledAt" IS NULL AND "CancelledById" IS NULL AND "CancellationReason" IS NULL)
                OR ("CancelledAt" IS NOT NULL AND "CancelledById" IS NOT NULL
                    AND "CancellationReason" IS NOT NULL AND length(btrim("CancellationReason")) > 0))
        );
        CREATE INDEX "IX_payroll_vacations_employment_date"
            ON payroll_vacations ("ClientId", "EmploymentRequestId", "StartDate");
        CREATE INDEX "IX_payroll_vacations_RecordedById" ON payroll_vacations ("RecordedById");
        CREATE INDEX "IX_payroll_vacations_CancelledById" ON payroll_vacations ("CancelledById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_vacations IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_vacations) THEN
                RAISE EXCEPTION 'Preserve o histórico de férias; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE payroll_vacations;
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261214000200_AddPayrollAbsences")]
public sealed class AddPayrollAbsences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE payroll_absences (
            "Id" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "EmploymentRequestId" uuid NOT NULL,
            "StartDate" date NOT NULL,
            "RecordedById" uuid NOT NULL,
            "RecordedAt" timestamptz NOT NULL,
            "LastDay" date NULL,
            "ClosedById" uuid NULL,
            "ClosedAt" timestamptz NULL,
            CONSTRAINT "PK_payroll_absences" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_payroll_absences_employment"
                FOREIGN KEY ("ClientId", "EmploymentRequestId")
                REFERENCES payroll_employments ("ClientId", "RequestId") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_absences_actor"
                FOREIGN KEY ("RecordedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_absences_closed_by"
                FOREIGN KEY ("ClosedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_payroll_absences_closure" CHECK (
                ("LastDay" IS NULL AND "ClosedAt" IS NULL AND "ClosedById" IS NULL)
                OR ("LastDay" IS NOT NULL AND "LastDay" >= "StartDate" AND "ClosedAt" IS NOT NULL AND "ClosedById" IS NOT NULL))
        );
        CREATE UNIQUE INDEX "IX_payroll_absences_start"
            ON payroll_absences ("ClientId", "EmploymentRequestId", "StartDate");
        CREATE UNIQUE INDEX "IX_payroll_absences_open"
            ON payroll_absences ("ClientId", "EmploymentRequestId") WHERE "LastDay" IS NULL;
        CREATE INDEX "IX_payroll_absences_RecordedById" ON payroll_absences ("RecordedById");
        CREATE INDEX "IX_payroll_absences_ClosedById" ON payroll_absences ("ClosedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_absences IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_absences) THEN
                RAISE EXCEPTION 'Preserve o histórico de afastamentos; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE payroll_absences;
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261206000400_AddPayrollMonths")]
public sealed class AddPayrollMonths : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE payroll_months (
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "OpenedById" uuid NOT NULL,
            "OpenedAt" timestamptz NOT NULL,
            "ProcessedById" uuid NULL,
            "ProcessedAt" timestamptz NULL,
            "ExternalReference" varchar(120) NULL,
            CONSTRAINT "PK_payroll_months" PRIMARY KEY ("ClientId", "Period"),
            CONSTRAINT "FK_payroll_months_client" FOREIGN KEY ("ClientId") REFERENCES clients ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_months_opened_by" FOREIGN KEY ("OpenedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_months_processed_by" FOREIGN KEY ("ProcessedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_payroll_months_period" CHECK (extract(day from "Period") = 1),
            CONSTRAINT "CK_payroll_months_processing" CHECK (
                ("ProcessedAt" IS NULL AND "ProcessedById" IS NULL AND "ExternalReference" IS NULL)
                OR ("ProcessedAt" IS NOT NULL AND "ProcessedById" IS NOT NULL))
        );
        CREATE INDEX "IX_payroll_months_OpenedById" ON payroll_months ("OpenedById");
        CREATE INDEX "IX_payroll_months_ProcessedById" ON payroll_months ("ProcessedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_months IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_months) THEN
                RAISE EXCEPTION 'Preserve as competências da folha; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE payroll_months;
        """);
}

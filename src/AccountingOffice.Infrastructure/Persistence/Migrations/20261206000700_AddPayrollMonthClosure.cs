using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261206000700_AddPayrollMonthClosure")]
public sealed class AddPayrollMonthClosure : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_months
            ADD COLUMN "ClosedAt" timestamptz NULL,
            ADD COLUMN "ClosedById" uuid NULL,
            ADD CONSTRAINT "FK_payroll_months_closed_by"
                FOREIGN KEY ("ClosedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_payroll_months_closure" CHECK (
                ("ClosedAt" IS NULL AND "ClosedById" IS NULL)
                OR ("ClosedAt" IS NOT NULL AND "ClosedById" IS NOT NULL AND "ProcessedAt" IS NOT NULL));
        CREATE INDEX "IX_payroll_months_ClosedById" ON payroll_months ("ClosedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_months IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_months WHERE "ClosedAt" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve o histórico de fechamento da folha; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE payroll_months DROP COLUMN "ClosedAt", DROP COLUMN "ClosedById";
        """);
}

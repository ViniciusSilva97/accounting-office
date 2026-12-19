using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261214000100_AddPayrollVacationConfirmation")]
public sealed class AddPayrollVacationConfirmation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_vacations
            ADD COLUMN "ConfirmedAt" timestamptz NULL,
            ADD COLUMN "ConfirmedById" uuid NULL,
            ADD COLUMN "ConfirmationReference" varchar(120) NULL,
            ADD CONSTRAINT "FK_payroll_vacations_confirmed_by"
                FOREIGN KEY ("ConfirmedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_payroll_vacations_confirmation" CHECK (
                ("ConfirmedAt" IS NULL AND "ConfirmedById" IS NULL AND "ConfirmationReference" IS NULL)
                OR ("ConfirmedAt" IS NOT NULL AND "ConfirmedById" IS NOT NULL
                    AND "CancelledAt" IS NULL
                    AND ("ConfirmationReference" IS NULL OR length(btrim("ConfirmationReference")) > 0)));
        CREATE INDEX "IX_payroll_vacations_ConfirmedById" ON payroll_vacations ("ConfirmedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_vacations IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_vacations WHERE "ConfirmedAt" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve as confirmações de férias; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE payroll_vacations
            DROP CONSTRAINT "CK_payroll_vacations_confirmation",
            DROP CONSTRAINT "FK_payroll_vacations_confirmed_by",
            DROP COLUMN "ConfirmationReference",
            DROP COLUMN "ConfirmedById",
            DROP COLUMN "ConfirmedAt";
        """);
}

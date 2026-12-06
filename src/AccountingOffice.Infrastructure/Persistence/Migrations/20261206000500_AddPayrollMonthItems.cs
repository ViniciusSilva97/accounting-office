using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261206000500_AddPayrollMonthItems")]
public sealed class AddPayrollMonthItems : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE payroll_month_items (
            "Id" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "Title" varchar(180) NOT NULL,
            "OpenedById" uuid NOT NULL,
            "OpenedAt" timestamptz NOT NULL,
            "ResolvedById" uuid NULL,
            "ResolvedAt" timestamptz NULL,
            CONSTRAINT "PK_payroll_month_items" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_payroll_month_items_month" FOREIGN KEY ("ClientId", "Period")
                REFERENCES payroll_months ("ClientId", "Period") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_month_items_opened_by" FOREIGN KEY ("OpenedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_month_items_resolved_by" FOREIGN KEY ("ResolvedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_payroll_month_items_resolution" CHECK (
                ("ResolvedAt" IS NULL AND "ResolvedById" IS NULL) OR ("ResolvedAt" IS NOT NULL AND "ResolvedById" IS NOT NULL))
        );
        CREATE UNIQUE INDEX "IX_payroll_month_items_ClientId_Period_Title" ON payroll_month_items ("ClientId", "Period", "Title");
        CREATE INDEX "IX_payroll_month_items_OpenedById" ON payroll_month_items ("OpenedById");
        CREATE INDEX "IX_payroll_month_items_ResolvedById" ON payroll_month_items ("ResolvedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_month_items IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_month_items) THEN
                RAISE EXCEPTION 'Preserve o histórico de pendências da folha; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE payroll_month_items;
        """);
}

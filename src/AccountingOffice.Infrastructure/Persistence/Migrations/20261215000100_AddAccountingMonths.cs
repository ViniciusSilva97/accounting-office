using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261215000100_AddAccountingMonths")]
public sealed class AddAccountingMonths : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE accounting_months (
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "OpenedById" uuid NOT NULL,
            "OpenedAt" timestamptz NOT NULL,
            "Checklist" integer NOT NULL DEFAULT 0,
            "ReviewedById" uuid NULL,
            "ReviewedAt" timestamptz NULL,
            CONSTRAINT "PK_accounting_months" PRIMARY KEY ("ClientId", "Period"),
            CONSTRAINT "FK_accounting_months_clients_ClientId"
                FOREIGN KEY ("ClientId") REFERENCES clients ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_accounting_months_team_members_OpenedById"
                FOREIGN KEY ("OpenedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_accounting_months_team_members_ReviewedById"
                FOREIGN KEY ("ReviewedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_accounting_months_period" CHECK (EXTRACT(DAY FROM "Period") = 1),
            CONSTRAINT "CK_accounting_months_checklist" CHECK ("Checklist" BETWEEN 0 AND 7),
            CONSTRAINT "CK_accounting_months_review" CHECK (
                ("ReviewedAt" IS NULL AND "ReviewedById" IS NULL)
                OR ("ReviewedAt" IS NOT NULL AND "ReviewedById" IS NOT NULL AND "Checklist" = 7))
        );
        CREATE TABLE accounting_month_items (
            "Id" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "Title" varchar(180) NOT NULL,
            "OpenedById" uuid NOT NULL,
            "OpenedAt" timestamptz NOT NULL,
            "ResolvedById" uuid NULL,
            "ResolvedAt" timestamptz NULL,
            CONSTRAINT "PK_accounting_month_items" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_accounting_month_items_accounting_months_ClientId_Period"
                FOREIGN KEY ("ClientId", "Period") REFERENCES accounting_months ("ClientId", "Period") ON DELETE RESTRICT,
            CONSTRAINT "FK_accounting_month_items_team_members_OpenedById"
                FOREIGN KEY ("OpenedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_accounting_month_items_team_members_ResolvedById"
                FOREIGN KEY ("ResolvedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_accounting_month_items_resolution" CHECK (("ResolvedAt" IS NULL) = ("ResolvedById" IS NULL))
        );
        CREATE INDEX "IX_accounting_months_OpenedById" ON accounting_months ("OpenedById");
        CREATE INDEX "IX_accounting_months_ReviewedById" ON accounting_months ("ReviewedById");
        CREATE INDEX "IX_accounting_month_items_ClientId_Period" ON accounting_month_items ("ClientId", "Period");
        CREATE INDEX "IX_accounting_month_items_OpenedById" ON accounting_month_items ("OpenedById");
        CREATE INDEX "IX_accounting_month_items_ResolvedById" ON accounting_month_items ("ResolvedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE accounting_months, accounting_month_items IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM accounting_months) THEN
                RAISE EXCEPTION 'Preserve as competências contábeis e suas pendências; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE accounting_month_items;
        DROP TABLE accounting_months;
        """);
}

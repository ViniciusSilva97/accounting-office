using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261215000200_AddAccountingMonthEvidence")]
public sealed class AddAccountingMonthEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE accounting_month_evidence (
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "Id" uuid NOT NULL,
            "VersionId" uuid NOT NULL,
            "DocumentTitle" varchar(180) NOT NULL,
            "LinkedById" uuid NOT NULL,
            "LinkedAt" timestamptz NOT NULL,
            "RemovedById" uuid NULL,
            "RemovedAt" timestamptz NULL,
            CONSTRAINT "PK_accounting_month_evidence" PRIMARY KEY ("ClientId", "Period", "Id"),
            CONSTRAINT "FK_accounting_evidence_month"
                FOREIGN KEY ("ClientId", "Period") REFERENCES accounting_months ("ClientId", "Period") ON DELETE RESTRICT,
            CONSTRAINT "FK_accounting_evidence_version"
                FOREIGN KEY ("VersionId") REFERENCES client_document_versions ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_accounting_evidence_linked_by"
                FOREIGN KEY ("LinkedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_accounting_evidence_removed_by"
                FOREIGN KEY ("RemovedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_accounting_month_evidence_removal" CHECK (("RemovedAt" IS NULL) = ("RemovedById" IS NULL))
        );
        CREATE UNIQUE INDEX "IX_accounting_month_evidence_active"
            ON accounting_month_evidence ("ClientId", "Period", "VersionId") WHERE "RemovedAt" IS NULL;
        CREATE INDEX "IX_accounting_month_evidence_VersionId" ON accounting_month_evidence ("VersionId");
        CREATE INDEX "IX_accounting_month_evidence_LinkedById" ON accounting_month_evidence ("LinkedById");
        CREATE INDEX "IX_accounting_month_evidence_RemovedById" ON accounting_month_evidence ("RemovedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE accounting_month_evidence IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM accounting_month_evidence) THEN
                RAISE EXCEPTION 'Preserve os comprovantes vinculados à competência; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE accounting_month_evidence;
        """);
}

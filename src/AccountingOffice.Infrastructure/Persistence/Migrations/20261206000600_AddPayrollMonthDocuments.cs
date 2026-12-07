using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261206000600_AddPayrollMonthDocuments")]
public sealed class AddPayrollMonthDocuments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE payroll_month_documents (
            "Id" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "VersionId" uuid NOT NULL,
            "Kind" varchar(20) NOT NULL,
            "LinkedById" uuid NOT NULL,
            "LinkedAt" timestamptz NOT NULL,
            "RemovedById" uuid NULL,
            "RemovedAt" timestamptz NULL,
            CONSTRAINT "PK_payroll_month_documents" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_payroll_month_documents_month" FOREIGN KEY ("ClientId", "Period")
                REFERENCES payroll_months ("ClientId", "Period") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_month_documents_version" FOREIGN KEY ("VersionId")
                REFERENCES client_document_versions ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_month_documents_linked_by" FOREIGN KEY ("LinkedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_month_documents_removed_by" FOREIGN KEY ("RemovedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_payroll_month_documents_kind" CHECK ("Kind" IN ('Receipt', 'Guide')),
            CONSTRAINT "CK_payroll_month_documents_removal" CHECK (
                ("RemovedAt" IS NULL AND "RemovedById" IS NULL) OR ("RemovedAt" IS NOT NULL AND "RemovedById" IS NOT NULL))
        );
        CREATE UNIQUE INDEX "IX_payroll_month_documents_active"
            ON payroll_month_documents ("ClientId", "Period", "VersionId") WHERE "RemovedAt" IS NULL;
        CREATE INDEX "IX_payroll_month_documents_ClientId_Period" ON payroll_month_documents ("ClientId", "Period");
        CREATE INDEX "IX_payroll_month_documents_VersionId" ON payroll_month_documents ("VersionId");
        CREATE INDEX "IX_payroll_month_documents_LinkedById" ON payroll_month_documents ("LinkedById");
        CREATE INDEX "IX_payroll_month_documents_RemovedById" ON payroll_month_documents ("RemovedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_month_documents IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_month_documents) THEN
                RAISE EXCEPTION 'Preserve os vínculos de recibos e guias da folha; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE payroll_month_documents;
        """);
}

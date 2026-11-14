using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261114000200_AddFiscalRoutineEvidence")]
public sealed class AddFiscalRoutineEvidence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fiscal_routine_evidence (
            "Id" uuid PRIMARY KEY,
            "RoutineId" uuid NOT NULL REFERENCES fiscal_routines("Id") ON DELETE RESTRICT,
            "VersionId" uuid NOT NULL REFERENCES client_document_versions("Id") ON DELETE RESTRICT,
            "RecordedById" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "RecordedAt" timestamptz NOT NULL,
            "RemovedById" uuid REFERENCES team_members("Id") ON DELETE RESTRICT,
            "RemovedAt" timestamptz,
            CONSTRAINT "CK_fiscal_evidence_removal" CHECK (("RemovedAt" IS NULL) = ("RemovedById" IS NULL))
        );
        CREATE UNIQUE INDEX "IX_fiscal_routine_evidence_RoutineId_VersionId"
            ON fiscal_routine_evidence ("RoutineId", "VersionId") WHERE "RemovedAt" IS NULL;
        CREATE INDEX "IX_fiscal_routine_evidence_RoutineId_RecordedAt_Id"
            ON fiscal_routine_evidence ("RoutineId", "RecordedAt", "Id");
        CREATE INDEX "IX_fiscal_routine_evidence_VersionId" ON fiscal_routine_evidence ("VersionId");
        CREATE INDEX "IX_fiscal_routine_evidence_RecordedById" ON fiscal_routine_evidence ("RecordedById");
        CREATE INDEX "IX_fiscal_routine_evidence_RemovedById" ON fiscal_routine_evidence ("RemovedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE fiscal_routine_evidence;");
}


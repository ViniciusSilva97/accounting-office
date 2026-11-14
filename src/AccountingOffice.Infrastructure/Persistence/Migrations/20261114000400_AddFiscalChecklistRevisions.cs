using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261114000400_AddFiscalChecklistRevisions")]
public sealed class AddFiscalChecklistRevisions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fiscal_checklist_revisions (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL REFERENCES offices("Id") ON DELETE RESTRICT,
            "Revision" integer NOT NULL CHECK ("Revision" > 0),
            "RecordedById" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "RecordedAt" timestamptz NOT NULL,
            "ReviewTitle" varchar(120) NOT NULL,
            "PendingTitle" varchar(120) NOT NULL,
            "ReleaseTitle" varchar(120) NOT NULL
        );
        CREATE UNIQUE INDEX "IX_fiscal_checklist_revisions_OfficeId_Revision"
            ON fiscal_checklist_revisions ("OfficeId", "Revision");
        CREATE INDEX "IX_fiscal_checklist_revisions_RecordedById"
            ON fiscal_checklist_revisions ("RecordedById");
        ALTER TABLE fiscal_routines ADD COLUMN "ChecklistRevisionId" uuid
            REFERENCES fiscal_checklist_revisions("Id") ON DELETE RESTRICT;
        CREATE INDEX "IX_fiscal_routines_ChecklistRevisionId" ON fiscal_routines ("ChecklistRevisionId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines DROP COLUMN "ChecklistRevisionId";
        DROP TABLE fiscal_checklist_revisions;
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261118000400_AddFiscalRoutineTemplateOrigin")]
public sealed class AddFiscalRoutineTemplateOrigin : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_template_revisions ADD CONSTRAINT "AK_fiscal_template_revisions_OfficeId_Id"
            UNIQUE ("OfficeId", "Id");
        ALTER TABLE fiscal_routines ADD COLUMN "TemplateRevisionId" uuid;
        ALTER TABLE fiscal_routines ADD CONSTRAINT "FK_fiscal_routines_template_origin"
            FOREIGN KEY ("OfficeId", "TemplateRevisionId")
            REFERENCES fiscal_template_revisions ("OfficeId", "Id") ON DELETE RESTRICT;
        ALTER TABLE fiscal_routines ADD CONSTRAINT "CK_fiscal_routines_single_origin"
            CHECK ("TemplateRevisionId" IS NULL OR "ChecklistRevisionId" IS NULL);
        CREATE INDEX "IX_fiscal_routines_OfficeId_TemplateRevisionId"
            ON fiscal_routines ("OfficeId", "TemplateRevisionId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_routines WHERE "TemplateRevisionId" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve a origem das competências; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE fiscal_routines DROP CONSTRAINT "CK_fiscal_routines_single_origin";
        ALTER TABLE fiscal_routines DROP CONSTRAINT "FK_fiscal_routines_template_origin";
        ALTER TABLE fiscal_routines DROP COLUMN "TemplateRevisionId";
        ALTER TABLE fiscal_template_revisions DROP CONSTRAINT "AK_fiscal_template_revisions_OfficeId_Id";
        """);
}

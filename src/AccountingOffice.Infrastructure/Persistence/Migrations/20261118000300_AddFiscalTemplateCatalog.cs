using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261118000300_AddFiscalTemplateCatalog")]
public sealed class AddFiscalTemplateCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fiscal_template_revisions (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL REFERENCES offices("Id") ON DELETE RESTRICT,
            "TemplateId" uuid NOT NULL CHECK ("TemplateId" <> '00000000-0000-0000-0000-000000000000'),
            "Revision" integer NOT NULL CHECK ("Revision" > 0),
            "Name" varchar(120) NOT NULL,
            "Service" varchar(120) NOT NULL,
            "Profile" varchar(120) NOT NULL,
            "EffectiveFrom" date NOT NULL CHECK (EXTRACT(DAY FROM "EffectiveFrom") = 1 AND "EffectiveFrom" > DATE '0001-01-01'),
            "RecordedById" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "RecordedAt" timestamptz NOT NULL,
            "ReviewTitle" varchar(120) NOT NULL,
            "PendingTitle" varchar(120) NOT NULL,
            "ReleaseTitle" varchar(120) NOT NULL
        );
        CREATE UNIQUE INDEX "IX_fiscal_template_revisions_OfficeId_TemplateId_Revision"
            ON fiscal_template_revisions ("OfficeId", "TemplateId", "Revision");
        CREATE UNIQUE INDEX "IX_fiscal_template_revisions_OfficeId_TemplateId_EffectiveFrom"
            ON fiscal_template_revisions ("OfficeId", "TemplateId", "EffectiveFrom");
        CREATE INDEX "IX_fiscal_template_revisions_RecordedById" ON fiscal_template_revisions ("RecordedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_template_revisions) THEN
                RAISE EXCEPTION 'O catálogo fiscal já possui revisões; preserve o histórico e use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_template_revisions;
        """);
}

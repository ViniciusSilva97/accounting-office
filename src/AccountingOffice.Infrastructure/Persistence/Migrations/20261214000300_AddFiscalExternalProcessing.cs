using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261214000300_AddFiscalExternalProcessing")]
public sealed class AddFiscalExternalProcessing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines
            ADD COLUMN "ExternalProcessedAt" timestamptz NULL,
            ADD COLUMN "ExternalProcessedById" uuid NULL,
            ADD COLUMN "ExternalProcessingReference" varchar(120) NULL,
            ADD CONSTRAINT "FK_fiscal_routines_external_processed_by"
                FOREIGN KEY ("ExternalProcessedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_fiscal_routines_external_processing" CHECK (
                ("ExternalProcessedAt" IS NULL AND "ExternalProcessedById" IS NULL AND "ExternalProcessingReference" IS NULL)
                OR ("ExternalProcessedAt" IS NOT NULL AND "ExternalProcessedById" IS NOT NULL
                    AND "CompletedSteps" = "TotalSteps"
                    AND ("ExternalProcessingReference" IS NULL OR length(btrim("ExternalProcessingReference")) > 0)));
        CREATE INDEX "IX_fiscal_routines_ExternalProcessedById" ON fiscal_routines ("ExternalProcessedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE fiscal_routines IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_routines WHERE "ExternalProcessedAt" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve os registros de apuração externa; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE fiscal_routines
            DROP CONSTRAINT "CK_fiscal_routines_external_processing",
            DROP CONSTRAINT "FK_fiscal_routines_external_processed_by",
            DROP COLUMN "ExternalProcessingReference",
            DROP COLUMN "ExternalProcessedById",
            DROP COLUMN "ExternalProcessedAt";
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261206000100_AddAdmissionReceipt")]
public sealed class AddAdmissionReceipt : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_employments ADD COLUMN "ReceiptVersionId" uuid NULL;
        ALTER TABLE payroll_employments ADD CONSTRAINT "FK_payroll_employments_receipt_version"
            FOREIGN KEY ("ReceiptVersionId") REFERENCES client_document_versions ("Id") ON DELETE RESTRICT;
        ALTER TABLE payroll_employments ADD CONSTRAINT "CK_payroll_employments_receipt"
            CHECK ("ReceiptVersionId" IS NULL OR "ExternalStatus" = 'Accepted');
        CREATE INDEX "IX_payroll_employments_ReceiptVersionId" ON payroll_employments ("ReceiptVersionId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_employments IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_employments WHERE "ReceiptVersionId" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve os comprovantes de retorno da admissão; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE payroll_employments DROP COLUMN "ReceiptVersionId";
        """);
}

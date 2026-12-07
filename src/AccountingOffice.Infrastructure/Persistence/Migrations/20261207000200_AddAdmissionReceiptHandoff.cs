using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261207000200_AddAdmissionReceiptHandoff")]
public sealed class AddAdmissionReceiptHandoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE service_request_activities
            ADD COLUMN "RelatedDocumentVersionId" uuid NULL,
            ADD CONSTRAINT "FK_service_request_activities_receipt_handoff_version"
                FOREIGN KEY ("RelatedDocumentVersionId") REFERENCES client_document_versions ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_service_request_activities_receipt_handoff" CHECK (
                ("Type" = 'ReceiptHandedOff' AND "RelatedDocumentId" IS NOT NULL AND "RelatedDocumentVersionId" IS NOT NULL)
                OR ("Type" <> 'ReceiptHandedOff' AND "RelatedDocumentVersionId" IS NULL)
            );
        CREATE INDEX "IX_service_request_activities_RelatedDocumentVersionId"
            ON service_request_activities ("RelatedDocumentVersionId");
        CREATE UNIQUE INDEX "IX_service_request_activities_receipt_handoff"
            ON service_request_activities ("RequestId", "RelatedDocumentVersionId")
            WHERE "RelatedDocumentVersionId" IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE service_request_activities IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM service_request_activities WHERE "Type" = 'ReceiptHandedOff') THEN
                RAISE EXCEPTION 'Preserve os registros de entrega de comprovantes; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE service_request_activities DROP COLUMN "RelatedDocumentVersionId";
        """);
}

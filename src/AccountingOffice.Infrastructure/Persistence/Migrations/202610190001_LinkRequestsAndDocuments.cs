using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610190001_LinkRequestsAndDocuments")]
public sealed class LinkRequestsAndDocuments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "RelatedDocumentId",
            table: "service_request_activities",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "service_request_document_links",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                Role = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                LinkedByKind = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                LinkedByActorId = table.Column<Guid>(type: "uuid", nullable: false),
                LinkedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                UnlinkedByKind = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: true),
                UnlinkedByActorId = table.Column<Guid>(type: "uuid", nullable: true),
                UnlinkedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_service_request_document_links", item => item.Id);
                table.ForeignKey(
                    name: "FK_service_request_document_links_client_documents_DocumentId",
                    column: item => item.DocumentId,
                    principalTable: "client_documents",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_service_request_document_links_service_requests_RequestId",
                    column: item => item.RequestId,
                    principalTable: "service_requests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_service_request_activities_RelatedDocumentId",
            table: "service_request_activities",
            column: "RelatedDocumentId");
        migrationBuilder.CreateIndex(
            name: "IX_service_request_document_links_DocumentId_LinkedAt",
            table: "service_request_document_links",
            columns: ["DocumentId", "LinkedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_service_request_document_links_RequestId_DocumentId",
            table: "service_request_document_links",
            columns: ["RequestId", "DocumentId"],
            unique: true,
            filter: "\"UnlinkedAt\" IS NULL");

        migrationBuilder.AddForeignKey(
            name: "FK_service_request_activities_client_documents_RelatedDocumentId",
            table: "service_request_activities",
            column: "RelatedDocumentId",
            principalTable: "client_documents",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "service_request_document_links");
        migrationBuilder.DropForeignKey(
            name: "FK_service_request_activities_client_documents_RelatedDocumentId",
            table: "service_request_activities");
        migrationBuilder.DropIndex(
            name: "IX_service_request_activities_RelatedDocumentId",
            table: "service_request_activities");
        migrationBuilder.DropColumn(
            name: "RelatedDocumentId",
            table: "service_request_activities");
    }
}


using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610180004_AddClientDocuments")]
public sealed class AddClientDocuments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "client_documents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                Title = table.Column<string>(
                    type: "character varying(180)",
                    maxLength: 180,
                    nullable: false),
                Category = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                Competence = table.Column<DateOnly>(type: "date", nullable: true),
                Status = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                DeliveredVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                DeliveredAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_client_documents", item => item.Id);
                table.ForeignKey(
                    name: "FK_client_documents_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_client_documents_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "client_document_versions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                Number = table.Column<int>(type: "integer", nullable: false),
                StorageKey = table.Column<string>(
                    type: "character varying(500)",
                    maxLength: 500,
                    nullable: false),
                OriginalFileName = table.Column<string>(
                    type: "character varying(255)",
                    maxLength: 255,
                    nullable: false),
                ContentType = table.Column<string>(
                    type: "character varying(100)",
                    maxLength: 100,
                    nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                Sha256 = table.Column<string>(
                    type: "character varying(64)",
                    maxLength: 64,
                    nullable: false),
                UploadedByKind = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                UploadedById = table.Column<Guid>(type: "uuid", nullable: false),
                UploadedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_client_document_versions", item => item.Id);
                table.ForeignKey(
                    name: "FK_client_document_versions_client_documents_DocumentId",
                    column: item => item.DocumentId,
                    principalTable: "client_documents",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "client_document_activities",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorKind = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                PreviousStatus = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                CurrentStatus = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_client_document_activities", item => item.Id);
                table.ForeignKey(
                    name: "FK_client_document_activities_client_documents_DocumentId",
                    column: item => item.DocumentId,
                    principalTable: "client_documents",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_client_documents_ClientId_Category_Competence",
            table: "client_documents",
            columns: ["ClientId", "Category", "Competence"]);
        migrationBuilder.CreateIndex(
            name: "IX_client_documents_OfficeId_Status_UpdatedAt",
            table: "client_documents",
            columns: ["OfficeId", "Status", "UpdatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_client_document_versions_DocumentId_Number",
            table: "client_document_versions",
            columns: ["DocumentId", "Number"],
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_client_document_versions_StorageKey",
            table: "client_document_versions",
            column: "StorageKey",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_client_document_activities_DocumentId_OccurredAt",
            table: "client_document_activities",
            columns: ["DocumentId", "OccurredAt"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "client_document_activities");
        migrationBuilder.DropTable(name: "client_document_versions");
        migrationBuilder.DropTable(name: "client_documents");
    }
}


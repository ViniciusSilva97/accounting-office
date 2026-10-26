using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610260001_AddSecureSupportInbox")]
public sealed class AddSecureSupportInbox : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "support_conversations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedByContactId = table.Column<Guid>(type: "uuid", nullable: false),
                Subject = table.Column<string>(
                    type: "character varying(180)",
                    maxLength: 180,
                    nullable: false),
                Status = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                RelatedServiceRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                RelatedDocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                AssignedToMemberId = table.Column<Guid>(type: "uuid", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                ClosedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_support_conversations", item => item.Id);
                table.ForeignKey(
                    name: "FK_support_conversations_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_support_conversations_client_contacts_CreatedByContactId",
                    column: item => item.CreatedByContactId,
                    principalTable: "client_contacts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_support_conversations_client_documents_RelatedDocumentId",
                    column: item => item.RelatedDocumentId,
                    principalTable: "client_documents",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_support_conversations_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_support_conversations_service_requests_RelatedServiceRequestId",
                    column: item => item.RelatedServiceRequestId,
                    principalTable: "service_requests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_support_conversations_team_members_AssignedToMemberId",
                    column: item => item.AssignedToMemberId,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "support_conversation_entries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    nullable: true),
                CurrentStatus = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                Message = table.Column<string>(
                    type: "character varying(4000)",
                    maxLength: 4000,
                    nullable: true),
                OccurredAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_support_conversation_entries", item => item.Id);
                table.ForeignKey(
                    name: "FK_support_conversation_entries_support_conversations_ConversationId",
                    column: item => item.ConversationId,
                    principalTable: "support_conversations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_support_conversation_entries_ConversationId_OccurredAt",
            table: "support_conversation_entries",
            columns: ["ConversationId", "OccurredAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_support_conversations_AssignedToMemberId",
            table: "support_conversations",
            column: "AssignedToMemberId");
        migrationBuilder.CreateIndex(
            name: "IX_support_conversations_ClientId_Status_UpdatedAt",
            table: "support_conversations",
            columns: ["ClientId", "Status", "UpdatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_support_conversations_CreatedByContactId",
            table: "support_conversations",
            column: "CreatedByContactId");
        migrationBuilder.CreateIndex(
            name: "IX_support_conversations_OfficeId_Status_UpdatedAt",
            table: "support_conversations",
            columns: ["OfficeId", "Status", "UpdatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_support_conversations_RelatedDocumentId",
            table: "support_conversations",
            column: "RelatedDocumentId");
        migrationBuilder.CreateIndex(
            name: "IX_support_conversations_RelatedServiceRequestId",
            table: "support_conversations",
            column: "RelatedServiceRequestId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "support_conversation_entries");
        migrationBuilder.DropTable(name: "support_conversations");
    }
}

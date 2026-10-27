using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610180001_AddServiceRequests")]
public sealed class AddServiceRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "service_requests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedByContactId = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                Priority = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                Status = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                Title = table.Column<string>(
                    type: "character varying(180)",
                    maxLength: 180,
                    nullable: false),
                Description = table.Column<string>(
                    type: "character varying(4000)",
                    maxLength: 4000,
                    nullable: false),
                DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                AssignedTo = table.Column<Guid>(type: "uuid", nullable: true),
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
                table.PrimaryKey("PK_service_requests", item => item.Id);
                table.ForeignKey(
                    name: "FK_service_requests_client_contacts_CreatedByContactId",
                    column: item => item.CreatedByContactId,
                    principalTable: "client_contacts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_service_requests_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_service_requests_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_service_requests_team_members_AssignedTo",
                    column: item => item.AssignedTo,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "service_request_activities",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                RequestId = table.Column<Guid>(type: "uuid", nullable: false),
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
                OccurredAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_service_request_activities", item => item.Id);
                table.ForeignKey(
                    name: "FK_service_request_activities_service_requests_RequestId",
                    column: item => item.RequestId,
                    principalTable: "service_requests",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_service_request_activities_RequestId_OccurredAt",
            table: "service_request_activities",
            columns: ["RequestId", "OccurredAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_service_requests_AssignedTo",
            table: "service_requests",
            column: "AssignedTo");
        migrationBuilder.CreateIndex(
            name: "IX_service_requests_ClientId_Status_UpdatedAt",
            table: "service_requests",
            columns: ["ClientId", "Status", "UpdatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_service_requests_CreatedByContactId",
            table: "service_requests",
            column: "CreatedByContactId");
        migrationBuilder.CreateIndex(
            name: "IX_service_requests_OfficeId_Status_UpdatedAt",
            table: "service_requests",
            columns: ["OfficeId", "Status", "UpdatedAt"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "service_request_activities");
        migrationBuilder.DropTable(name: "service_requests");
    }
}


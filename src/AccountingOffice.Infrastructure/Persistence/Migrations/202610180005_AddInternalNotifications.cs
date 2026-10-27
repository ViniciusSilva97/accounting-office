using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610180005_AddInternalNotifications")]
public sealed class AddInternalNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "internal_notifications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                ReferenceId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                ReadAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_internal_notifications", item => item.Id);
                table.ForeignKey(
                    name: "FK_internal_notifications_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_internal_notifications_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_internal_notifications_team_members_RecipientId",
                    column: item => item.RecipientId,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_internal_notifications_ClientId_CreatedAt",
            table: "internal_notifications",
            columns: ["ClientId", "CreatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_internal_notifications_OfficeId_RecipientId_ReadAt_CreatedAt",
            table: "internal_notifications",
            columns: ["OfficeId", "RecipientId", "ReadAt", "CreatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_internal_notifications_RecipientId",
            table: "internal_notifications",
            column: "RecipientId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "internal_notifications");
    }
}


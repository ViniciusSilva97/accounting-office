using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610160003_AddPortalIdentity")]
public sealed class AddPortalIdentity : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "client_portal_invitations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                ContactId = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                TokenHash = table.Column<string>(
                    type: "character varying(64)",
                    maxLength: 64,
                    nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_client_portal_invitations", item => item.Id);
                table.ForeignKey(
                    name: "FK_client_portal_invitations_client_contacts_ContactId",
                    column: item => item.ContactId,
                    principalTable: "client_contacts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_client_portal_invitations_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_client_portal_invitations_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_client_portal_invitations_team_members_CreatedBy",
                    column: item => item.CreatedBy,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.DropForeignKey(
            name: "FK_identity_users_team_members_TeamMemberId",
            table: "identity_users");
        migrationBuilder.DropIndex(
            name: "IX_identity_users_TeamMemberId",
            table: "identity_users");
        migrationBuilder.AlterColumn<Guid>(
            name: "TeamMemberId",
            table: "identity_users",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");
        migrationBuilder.AlterColumn<string>(
            name: "Role",
            table: "identity_users",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20);
        migrationBuilder.AddColumn<Guid>(
            name: "ClientContactId",
            table: "identity_users",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "ClientId",
            table: "identity_users",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<bool>(
            name: "PortalAccessEnabled",
            table: "identity_users",
            type: "boolean",
            nullable: false,
            defaultValue: false);
        migrationBuilder.AddColumn<Guid>(
            name: "PortalInvitationId",
            table: "identity_users",
            type: "uuid",
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "UserKind",
            table: "identity_users",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "OfficeMember");

        migrationBuilder.CreateIndex(
            name: "IX_client_portal_invitations_ClientId_ContactId",
            table: "client_portal_invitations",
            columns: ["ClientId", "ContactId"]);
        migrationBuilder.CreateIndex(
            name: "IX_client_portal_invitations_ContactId",
            table: "client_portal_invitations",
            column: "ContactId");
        migrationBuilder.CreateIndex(
            name: "IX_client_portal_invitations_CreatedBy",
            table: "client_portal_invitations",
            column: "CreatedBy");
        migrationBuilder.CreateIndex(
            name: "IX_client_portal_invitations_OfficeId",
            table: "client_portal_invitations",
            column: "OfficeId");
        migrationBuilder.CreateIndex(
            name: "IX_client_portal_invitations_TokenHash",
            table: "client_portal_invitations",
            column: "TokenHash",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_identity_users_ClientContactId",
            table: "identity_users",
            column: "ClientContactId",
            unique: true,
            filter: "\"ClientContactId\" IS NOT NULL");
        migrationBuilder.CreateIndex(
            name: "IX_identity_users_ClientId",
            table: "identity_users",
            column: "ClientId");
        migrationBuilder.CreateIndex(
            name: "IX_identity_users_PortalInvitationId",
            table: "identity_users",
            column: "PortalInvitationId",
            unique: true,
            filter: "\"PortalInvitationId\" IS NOT NULL");
        migrationBuilder.CreateIndex(
            name: "IX_identity_users_TeamMemberId",
            table: "identity_users",
            column: "TeamMemberId",
            unique: true,
            filter: "\"TeamMemberId\" IS NOT NULL");

        migrationBuilder.AddForeignKey(
            name: "FK_identity_users_client_contacts_ClientContactId",
            table: "identity_users",
            column: "ClientContactId",
            principalTable: "client_contacts",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_identity_users_client_portal_invitations_PortalInvitationId",
            table: "identity_users",
            column: "PortalInvitationId",
            principalTable: "client_portal_invitations",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_identity_users_clients_ClientId",
            table: "identity_users",
            column: "ClientId",
            principalTable: "clients",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_identity_users_team_members_TeamMemberId",
            table: "identity_users",
            column: "TeamMemberId",
            principalTable: "team_members",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "DELETE FROM identity_users WHERE \"UserKind\" = 'ClientContact';");
        migrationBuilder.DropForeignKey(
            name: "FK_identity_users_client_contacts_ClientContactId",
            table: "identity_users");
        migrationBuilder.DropForeignKey(
            name: "FK_identity_users_client_portal_invitations_PortalInvitationId",
            table: "identity_users");
        migrationBuilder.DropForeignKey(
            name: "FK_identity_users_clients_ClientId",
            table: "identity_users");
        migrationBuilder.DropForeignKey(
            name: "FK_identity_users_team_members_TeamMemberId",
            table: "identity_users");
        migrationBuilder.DropIndex(
            name: "IX_identity_users_ClientContactId",
            table: "identity_users");
        migrationBuilder.DropIndex(
            name: "IX_identity_users_ClientId",
            table: "identity_users");
        migrationBuilder.DropIndex(
            name: "IX_identity_users_PortalInvitationId",
            table: "identity_users");
        migrationBuilder.DropIndex(
            name: "IX_identity_users_TeamMemberId",
            table: "identity_users");
        migrationBuilder.DropColumn(name: "ClientContactId", table: "identity_users");
        migrationBuilder.DropColumn(name: "ClientId", table: "identity_users");
        migrationBuilder.DropColumn(name: "PortalAccessEnabled", table: "identity_users");
        migrationBuilder.DropColumn(name: "PortalInvitationId", table: "identity_users");
        migrationBuilder.DropColumn(name: "UserKind", table: "identity_users");
        migrationBuilder.AlterColumn<Guid>(
            name: "TeamMemberId",
            table: "identity_users",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty,
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);
        migrationBuilder.AlterColumn<string>(
            name: "Role",
            table: "identity_users",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: string.Empty,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20,
            oldNullable: true);
        migrationBuilder.CreateIndex(
            name: "IX_identity_users_TeamMemberId",
            table: "identity_users",
            column: "TeamMemberId",
            unique: true);
        migrationBuilder.AddForeignKey(
            name: "FK_identity_users_team_members_TeamMemberId",
            table: "identity_users",
            column: "TeamMemberId",
            principalTable: "team_members",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.DropTable(name: "client_portal_invitations");
    }
}


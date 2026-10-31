using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610310001_AddRequestMentions")]
public sealed class AddRequestMentions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "MentionedTeamMemberId",
            table: "service_request_activities",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_service_request_activities_MentionedTeamMemberId",
            table: "service_request_activities",
            column: "MentionedTeamMemberId");

        migrationBuilder.AddForeignKey(
            name: "FK_service_request_activities_team_members_MentionedTeamMemberId",
            table: "service_request_activities",
            column: "MentionedTeamMemberId",
            principalTable: "team_members",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_service_request_activities_team_members_MentionedTeamMemberId",
            table: "service_request_activities");
        migrationBuilder.DropIndex(
            name: "IX_service_request_activities_MentionedTeamMemberId",
            table: "service_request_activities");
        migrationBuilder.DropColumn(
            name: "MentionedTeamMemberId",
            table: "service_request_activities");
    }
}

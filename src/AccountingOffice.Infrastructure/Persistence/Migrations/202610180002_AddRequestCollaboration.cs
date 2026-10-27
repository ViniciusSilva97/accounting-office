using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610180002_AddRequestCollaboration")]
public sealed class AddRequestCollaboration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ApprovalStatus",
            table: "service_requests",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "NotRequested");
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ApprovalRequestedAt",
            table: "service_requests",
            type: "timestamp with time zone",
            nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ApprovalDecidedAt",
            table: "service_requests",
            type: "timestamp with time zone",
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "Message",
            table: "service_request_activities",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "ApprovalStatus", table: "service_requests");
        migrationBuilder.DropColumn(name: "ApprovalRequestedAt", table: "service_requests");
        migrationBuilder.DropColumn(name: "ApprovalDecidedAt", table: "service_requests");
        migrationBuilder.DropColumn(name: "Message", table: "service_request_activities");
    }
}


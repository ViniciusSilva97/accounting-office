using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610180003_AddPasswordRecoveryAudit")]
public sealed class AddPasswordRecoveryAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "security_audit_events",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                Action = table.Column<string>(
                    type: "character varying(100)",
                    maxLength: 100,
                    nullable: false),
                MetadataJson = table.Column<string>(type: "jsonb", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_security_audit_events", item => item.Id);
                table.ForeignKey(
                    name: "FK_security_audit_events_identity_users_UserId",
                    column: item => item.UserId,
                    principalTable: "identity_users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_security_audit_events_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_security_audit_events_OfficeId_Action_OccurredAt",
            table: "security_audit_events",
            columns: ["OfficeId", "Action", "OccurredAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_security_audit_events_UserId_OccurredAt",
            table: "security_audit_events",
            columns: ["UserId", "OccurredAt"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "security_audit_events");
}


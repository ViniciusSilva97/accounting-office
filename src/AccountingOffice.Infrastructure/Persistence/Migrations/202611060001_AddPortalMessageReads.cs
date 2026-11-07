using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611060001_AddPortalMessageReads")]
public sealed class AddPortalMessageReads : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE portal_message_reads (
            "UserId" uuid NOT NULL REFERENCES identity_users("Id") ON DELETE CASCADE,
            "EntryId" uuid NOT NULL REFERENCES support_conversation_entries("Id") ON DELETE RESTRICT,
            "ReadAt" timestamp with time zone NOT NULL,
            PRIMARY KEY ("UserId", "EntryId")
        );
        CREATE INDEX "IX_portal_message_reads_entry" ON portal_message_reads ("EntryId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("portal_message_reads");
}

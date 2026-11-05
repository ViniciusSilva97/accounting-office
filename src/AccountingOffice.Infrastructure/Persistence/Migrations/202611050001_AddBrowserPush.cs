using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611050001_AddBrowserPush")]
public sealed class AddBrowserPush : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE live_message_receipts (
            "Id" uuid PRIMARY KEY,
            "UserId" uuid NOT NULL REFERENCES identity_users("Id") ON DELETE CASCADE,
            "ClientId" uuid NOT NULL,
            "ConversationId" uuid NOT NULL,
            "MessageHash" varchar(64) NOT NULL
        );
        CREATE TABLE browser_push_subscriptions (
            "Id" uuid PRIMARY KEY,
            "UserId" uuid NOT NULL REFERENCES identity_users("Id") ON DELETE CASCADE,
            "EndpointHash" varchar(64) NOT NULL UNIQUE,
            "ProtectedData" text NOT NULL,
            "LastAlertAt" timestamp with time zone NULL,
            "NextAttemptAt" timestamp with time zone NOT NULL,
            "ExpiresAt" timestamp with time zone NOT NULL,
            "Failures" integer NOT NULL
        );
        CREATE INDEX "IX_browser_push_due" ON browser_push_subscriptions ("NextAttemptAt");
        CREATE INDEX "IX_browser_push_user" ON browser_push_subscriptions ("UserId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("browser_push_subscriptions");
        migrationBuilder.DropTable("live_message_receipts");
    }
}

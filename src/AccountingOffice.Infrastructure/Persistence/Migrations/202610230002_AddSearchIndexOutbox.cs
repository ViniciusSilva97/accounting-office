using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610230002_AddSearchIndexOutbox")]
public sealed class AddSearchIndexOutbox : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "search_index_outbox",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                EntityType = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                ProcessedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
                NextAttemptAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
                Attempts = table.Column<int>(type: "integer", nullable: false),
                LastError = table.Column<string>(
                    type: "character varying(1000)",
                    maxLength: 1000,
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_search_index_outbox", item => item.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_search_index_outbox_EntityType_EntityId_OccurredAt",
            table: "search_index_outbox",
            columns: ["EntityType", "EntityId", "OccurredAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_search_index_outbox_ProcessedAt_NextAttemptAt_OccurredAt",
            table: "search_index_outbox",
            columns: ["ProcessedAt", "NextAttemptAt", "OccurredAt"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "search_index_outbox");
    }
}

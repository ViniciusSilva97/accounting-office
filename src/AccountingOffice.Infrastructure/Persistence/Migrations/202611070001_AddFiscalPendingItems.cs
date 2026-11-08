using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611070001_AddFiscalPendingItems")]
public sealed class AddFiscalPendingItems : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fiscal_pending_items (
            "Id" uuid PRIMARY KEY,
            "RoutineId" uuid NOT NULL REFERENCES fiscal_routines("Id") ON DELETE RESTRICT,
            "Title" varchar(180) NOT NULL,
            "OpenedAt" timestamp with time zone NOT NULL,
            "ResolvedAt" timestamp with time zone
        );
        CREATE INDEX "IX_fiscal_pending_items_RoutineId" ON fiscal_pending_items ("RoutineId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("fiscal_pending_items");
}

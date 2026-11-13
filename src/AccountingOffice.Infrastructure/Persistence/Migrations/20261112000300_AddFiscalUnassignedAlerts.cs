using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261112000300_AddFiscalUnassignedAlerts")]
public sealed class AddFiscalUnassignedAlerts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Marca a introdução dos tipos administrativos, que usam a estrutura de alertas existente.
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM internal_notifications WHERE "Type" IN ('FiscalUnassignedDueToday', 'FiscalUnassignedOverdue');
        """);
}

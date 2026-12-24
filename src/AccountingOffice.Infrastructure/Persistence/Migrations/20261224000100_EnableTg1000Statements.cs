using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261224000100_EnableTg1000Statements")]
public sealed class EnableTg1000Statements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE simplified_statement_mappings
            DROP CONSTRAINT "simplified_statement_mappings_Framework_check",
            ADD CONSTRAINT ck_statement_framework CHECK ("Framework" IN ('Tg1000', 'Tg1001', 'Tg1002'));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE simplified_statement_mappings
            DROP CONSTRAINT ck_statement_framework,
            ADD CONSTRAINT "simplified_statement_mappings_Framework_check"
                CHECK ("Framework" IN ('Tg1001', 'Tg1002'));
        """);
}

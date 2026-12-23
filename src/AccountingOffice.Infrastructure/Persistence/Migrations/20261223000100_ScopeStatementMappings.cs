using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261223000100_ScopeStatementMappings")]
public sealed class ScopeStatementMappings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE micro_statement_mappings RENAME TO simplified_statement_mappings;
        ALTER TABLE simplified_statement_mappings
            ADD COLUMN "Framework" text NOT NULL DEFAULT 'Tg1002'
                CHECK ("Framework" IN ('Tg1001', 'Tg1002')),
            DROP CONSTRAINT micro_statement_mappings_pkey;
        ALTER TABLE simplified_statement_mappings
            ALTER COLUMN "Framework" DROP DEFAULT,
            ADD PRIMARY KEY ("ClientId", "Period", "Framework", "Revision");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE simplified_statement_mappings IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM simplified_statement_mappings WHERE "Framework" = 'Tg1001') THEN
                RAISE EXCEPTION 'Preserve as rubricas da DRE das pequenas empresas.';
            END IF;
        END $$;
        ALTER TABLE simplified_statement_mappings DROP COLUMN "Framework";
        ALTER TABLE simplified_statement_mappings RENAME TO micro_statement_mappings;
        ALTER TABLE micro_statement_mappings ADD PRIMARY KEY ("ClientId", "Period", "Revision");
        """);
}

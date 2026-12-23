using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261222000100_AddMicroStatementMappings")]
public sealed class AddMicroStatementMappings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE micro_statement_mappings (
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "Revision" integer NOT NULL CHECK ("Revision" > 0),
            "Lines" jsonb NOT NULL CHECK (jsonb_typeof("Lines") = 'object' AND "Lines" <> '{}'::jsonb),
            "CreatedById" uuid NOT NULL REFERENCES team_members ("Id") ON DELETE RESTRICT,
            "CreatedAt" timestamptz NOT NULL,
            PRIMARY KEY ("ClientId", "Period", "Revision"),
            FOREIGN KEY ("ClientId", "Period") REFERENCES accounting_months ("ClientId", "Period") ON DELETE RESTRICT
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE micro_statement_mappings IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM micro_statement_mappings) THEN
                RAISE EXCEPTION 'Preserve as rubricas da DRE das microentidades.';
            END IF;
        END $$;
        DROP TABLE micro_statement_mappings;
        """);
}

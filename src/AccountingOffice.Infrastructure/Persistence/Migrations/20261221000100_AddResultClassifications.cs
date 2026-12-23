using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261221000100_AddResultClassifications")]
public sealed class AddResultClassifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE result_classifications (
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "Revision" integer NOT NULL CHECK ("Revision" > 0),
            "Categories" jsonb NOT NULL CHECK (jsonb_typeof("Categories") = 'object' AND "Categories" <> '{}'::jsonb),
            "CreatedById" uuid NOT NULL REFERENCES team_members ("Id") ON DELETE RESTRICT,
            "CreatedAt" timestamptz NOT NULL,
            PRIMARY KEY ("ClientId", "Period", "Revision"),
            FOREIGN KEY ("ClientId", "Period") REFERENCES accounting_months ("ClientId", "Period") ON DELETE RESTRICT
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE result_classifications IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM result_classifications) THEN
                RAISE EXCEPTION 'Preserve o histórico de classificações da DRE.';
            END IF;
        END $$;
        DROP TABLE result_classifications;
        """);
}

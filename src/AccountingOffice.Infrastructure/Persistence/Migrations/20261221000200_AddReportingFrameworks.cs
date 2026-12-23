using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261221000200_AddReportingFrameworks")]
public sealed class AddReportingFrameworks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE reporting_frameworks (
            "ClientId" uuid NOT NULL,
            "EffectiveFrom" date NOT NULL,
            "Revision" integer NOT NULL CHECK ("Revision" > 0),
            "Framework" text NOT NULL CHECK ("Framework" IN ('Tg1002','Tg1001','Tg1000','Full')),
            "CreatedById" uuid NOT NULL REFERENCES team_members ("Id") ON DELETE RESTRICT,
            "CreatedAt" timestamptz NOT NULL,
            PRIMARY KEY ("ClientId", "Revision"),
            FOREIGN KEY ("ClientId", "EffectiveFrom") REFERENCES accounting_months ("ClientId", "Period") ON DELETE RESTRICT
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE reporting_frameworks IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM reporting_frameworks) THEN
                RAISE EXCEPTION 'Preserve o histórico de modelos contábeis.';
            END IF;
        END $$;
        DROP TABLE reporting_frameworks;
        """);
}

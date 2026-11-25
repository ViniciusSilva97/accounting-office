using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261123000100_AddFiscalRoutineSlas")]
public sealed class AddFiscalRoutineSlas : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
        CREATE TABLE fiscal_routine_slas (
            "Id" uuid PRIMARY KEY, "OfficeId" uuid NOT NULL, "ClientId" uuid NOT NULL,
            "CreatedById" uuid NOT NULL, "CreatedAt" timestamptz NOT NULL,
            "DueAt" timestamptz NOT NULL CHECK ("DueAt" >= TIMESTAMPTZ '0002-01-01 UTC' AND "DueAt" < TIMESTAMPTZ '9999-01-01 UTC'),
            "TimezoneId" varchar(100) NOT NULL CHECK (length(btrim("TimezoneId")) > 0),
            "Reason" varchar(1000) NOT NULL CHECK (length(btrim("Reason")) > 0),
            "Version" integer NOT NULL CHECK ("Version" > 0), "IsCancelled" boolean NOT NULL,
            "ReleasedAt" timestamptz NULL, "ReleasedById" uuid NULL,
            "UpdatedById" uuid NOT NULL, "UpdatedAt" timestamptz NOT NULL,
            CHECK (("ReleasedAt" IS NULL AND "ReleasedById" IS NULL)
                OR ("ReleasedAt" IS NOT NULL AND "ReleasedById" IS NOT NULL AND NOT "IsCancelled")),
            FOREIGN KEY ("Id", "OfficeId", "ClientId") REFERENCES fiscal_routines("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("CreatedById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("UpdatedById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("ReleasedById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT
        );
        CREATE UNIQUE INDEX "IX_fiscal_sla_audit_version" ON audit_events ("ObjectId", (("MetadataJson"->'After'->>'Version')::integer))
            WHERE "ObjectType" = 'FiscalRoutineSla' AND "Action" = 'fiscal_sla.changed';
        """);
    protected override void Down(MigrationBuilder m) => m.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_routine_slas) OR EXISTS (SELECT 1 FROM audit_events WHERE "ObjectType" = 'FiscalRoutineSla') THEN
                RAISE EXCEPTION 'Preserve o SLA fiscal e seu resultado; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_routine_slas;
        DROP INDEX "IX_fiscal_sla_audit_version";
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261122000300_AddFiscalRoutineDependencies")]
public sealed class AddFiscalRoutineDependencies : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
        CREATE UNIQUE INDEX "IX_fiscal_routines_dependency_scope" ON fiscal_routines ("Id", "OfficeId", "ClientId", "Period");
        CREATE TABLE fiscal_routine_dependencies (
            "Id" uuid PRIMARY KEY, "OfficeId" uuid NOT NULL, "ClientId" uuid NOT NULL,
            "RoutineId" uuid NOT NULL, "Period" date NOT NULL,
            "PrerequisiteId" uuid NOT NULL, "PrerequisitePeriod" date NOT NULL,
            "CreatedById" uuid NOT NULL, "CreatedAt" timestamptz NOT NULL,
            "Reason" varchar(1000) NOT NULL CHECK (length(btrim("Reason")) > 0),
            "CancelledById" uuid NULL, "CancelledAt" timestamptz NULL, "CancellationReason" varchar(1000) NULL,
            CHECK ("PrerequisitePeriod" < "Period" AND "RoutineId" <> "PrerequisiteId"),
            CHECK (("CancelledById" IS NULL AND "CancelledAt" IS NULL AND "CancellationReason" IS NULL)
                OR ("CancelledById" IS NOT NULL AND "CancelledAt" IS NOT NULL AND "CancellationReason" IS NOT NULL AND length(btrim("CancellationReason")) > 0)),
            FOREIGN KEY ("RoutineId", "OfficeId", "ClientId", "Period") REFERENCES fiscal_routines("Id", "OfficeId", "ClientId", "Period") ON DELETE RESTRICT,
            FOREIGN KEY ("PrerequisiteId", "OfficeId", "ClientId", "PrerequisitePeriod") REFERENCES fiscal_routines("Id", "OfficeId", "ClientId", "Period") ON DELETE RESTRICT,
            FOREIGN KEY ("CreatedById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("CancelledById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT
        );
        CREATE UNIQUE INDEX "IX_fiscal_dependency_active" ON fiscal_routine_dependencies ("RoutineId", "PrerequisiteId") WHERE "CancelledAt" IS NULL;
        """);
    protected override void Down(MigrationBuilder m) => m.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_routine_dependencies)
                OR EXISTS (SELECT 1 FROM audit_events WHERE "Action" IN ('fiscal_routine.dependency_added','fiscal_routine.dependency_cancelled')) THEN
                RAISE EXCEPTION 'Preserve as dependências fiscais; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_routine_dependencies;
        DROP INDEX "IX_fiscal_routines_dependency_scope";
        """);
}

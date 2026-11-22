using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261122000200_AddFiscalObligations")]
public sealed class AddFiscalObligations : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
        CREATE UNIQUE INDEX "IX_clients_obligation_scope" ON clients ("Id", "OfficeId");
        CREATE TABLE fiscal_obligations (
            "Id" uuid PRIMARY KEY, "OfficeId" uuid NOT NULL, "ClientId" uuid NOT NULL,
            "Period" date NOT NULL CHECK (EXTRACT(DAY FROM "Period") = 1 AND "Period" > DATE '0001-01-01' AND "Period" < DATE '9999-01-01'),
            "Title" varchar(160) NOT NULL CHECK (length(btrim("Title")) > 0),
            "DueDate" date NOT NULL CHECK ("DueDate" > DATE '0001-01-01' AND "DueDate" < DATE '9999-01-01'),
            "AssigneeId" uuid NULL, "Reference" varchar(500) NOT NULL,
            "Status" varchar(20) NOT NULL CHECK ("Status" IN ('Pending','Completed','Cancelled')),
            "Version" integer NOT NULL CHECK ("Version" > 0), "CreatedById" uuid NOT NULL,
            "CreatedAt" timestamptz NOT NULL, "UpdatedById" uuid NOT NULL, "UpdatedAt" timestamptz NOT NULL,
            FOREIGN KEY ("ClientId", "OfficeId") REFERENCES clients("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("AssigneeId", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("CreatedById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("UpdatedById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT
        );
        CREATE INDEX "IX_fiscal_obligations_due" ON fiscal_obligations ("OfficeId", "DueDate", "Id");
        CREATE INDEX "IX_fiscal_obligations_period" ON fiscal_obligations ("ClientId", "Period");
        CREATE UNIQUE INDEX "IX_fiscal_obligation_audit_version" ON audit_events ("ObjectId", (("MetadataJson"->'After'->>'Version')::integer))
            WHERE "ObjectType" = 'FiscalObligation' AND "Action" = 'fiscal_obligation.changed';
        """);
    protected override void Down(MigrationBuilder m) => m.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_obligations) OR EXISTS (SELECT 1 FROM audit_events WHERE "ObjectType" = 'FiscalObligation') THEN
                RAISE EXCEPTION 'Preserve as obrigações e seu histórico; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_obligations;
        DROP INDEX "IX_fiscal_obligation_audit_version";
        DROP INDEX "IX_clients_obligation_scope";
        """);
}

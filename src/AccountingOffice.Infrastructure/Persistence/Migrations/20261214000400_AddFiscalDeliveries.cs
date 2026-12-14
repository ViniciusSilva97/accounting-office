using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261214000400_AddFiscalDeliveries")]
public sealed class AddFiscalDeliveries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fiscal_deliveries (
            "Id" uuid NOT NULL,
            "RoutineId" uuid NOT NULL,
            "VersionId" uuid NOT NULL,
            "Recipient" varchar(180) NOT NULL,
            "DeliveredOn" date NOT NULL,
            "Channel" varchar(20) NOT NULL,
            "Reference" varchar(500) NULL,
            "RecordedById" uuid NOT NULL,
            "RecordedAt" timestamptz NOT NULL,
            CONSTRAINT "PK_fiscal_deliveries" PRIMARY KEY ("Id"),
            CONSTRAINT "FK_fiscal_deliveries_fiscal_routines_RoutineId"
                FOREIGN KEY ("RoutineId") REFERENCES fiscal_routines ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_fiscal_deliveries_client_document_versions_VersionId"
                FOREIGN KEY ("VersionId") REFERENCES client_document_versions ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_fiscal_deliveries_team_members_RecordedById"
                FOREIGN KEY ("RecordedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_fiscal_deliveries_channel" CHECK ("Channel" IN ('InPerson', 'Message', 'Email'))
        );
        CREATE UNIQUE INDEX "IX_fiscal_deliveries_RoutineId_VersionId" ON fiscal_deliveries ("RoutineId", "VersionId");
        CREATE INDEX "IX_fiscal_deliveries_VersionId" ON fiscal_deliveries ("VersionId");
        CREATE INDEX "IX_fiscal_deliveries_RecordedById" ON fiscal_deliveries ("RecordedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE fiscal_deliveries IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_deliveries) THEN
                RAISE EXCEPTION 'Preserve os registros de entrega fiscal; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_deliveries;
        """);
}

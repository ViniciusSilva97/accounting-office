using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261207000100_AddOfficeServiceRequestOrigin")]
public sealed class AddOfficeServiceRequestOrigin : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE service_requests
            ALTER COLUMN "CreatedByContactId" DROP NOT NULL,
            ADD COLUMN "CreatedByOfficeMemberId" uuid NULL,
            ADD COLUMN "IntakeChannel" varchar(20) NULL,
            ADD CONSTRAINT "FK_service_requests_opened_by_member"
                FOREIGN KEY ("CreatedByOfficeMemberId") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_service_requests_opening_actor" CHECK (
                ("CreatedByContactId" IS NOT NULL AND "CreatedByOfficeMemberId" IS NULL AND "IntakeChannel" IS NULL)
                OR ("CreatedByContactId" IS NULL AND "CreatedByOfficeMemberId" IS NOT NULL
                    AND "IntakeChannel" IS NOT NULL AND "IntakeChannel" IN ('Phone', 'InPerson', 'Message', 'Email')));
        CREATE INDEX "IX_service_requests_CreatedByOfficeMemberId" ON service_requests ("CreatedByOfficeMemberId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE service_requests IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM service_requests WHERE "CreatedByOfficeMemberId" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve a origem dos pedidos abertos pelo escritório; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE service_requests
            DROP CONSTRAINT "CK_service_requests_opening_actor",
            DROP COLUMN "CreatedByOfficeMemberId",
            DROP COLUMN "IntakeChannel",
            ALTER COLUMN "CreatedByContactId" SET NOT NULL;
        """);
}

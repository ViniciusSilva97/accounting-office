using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261128000100_AddServiceRequestKind")]
public sealed class AddServiceRequestKind : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE service_requests ADD COLUMN "Kind" varchar(30) NULL;
        ALTER TABLE service_requests ADD CONSTRAINT "CK_service_requests_kind"
            CHECK ("Kind" IS NULL OR ("Kind" = 'PayrollAdmission' AND "Type" = 'Payroll'));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE service_requests IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM service_requests WHERE "Kind" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve a classificação das solicitações; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE service_requests DROP COLUMN "Kind";
        """);
}

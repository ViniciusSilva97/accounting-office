using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261205000200_AddAdmissionExternalProcessing")]
public sealed class AddAdmissionExternalProcessing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE payroll_employments
            ADD COLUMN "ExternalStatus" varchar(20) NOT NULL DEFAULT 'AwaitingSend',
            ADD COLUMN "ExternalVersion" integer NOT NULL DEFAULT 0,
            ADD COLUMN "ExternalReference" varchar(120) NULL;
        ALTER TABLE payroll_employments ADD CONSTRAINT "CK_payroll_employments_external_status" CHECK (
            ("ExternalStatus" = 'AwaitingSend' AND "ExternalVersion" = 0 AND "ExternalReference" IS NULL)
            OR ("ExternalStatus" IN ('Sent', 'Accepted', 'Rejected') AND "ExternalVersion" > 0));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE payroll_employments, service_request_activities IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_employments WHERE "ExternalVersion" > 0)
                OR EXISTS (SELECT 1 FROM service_request_activities WHERE "Type" = 'ExternalProcessing') THEN
                RAISE EXCEPTION 'Preserve os registros de processamento externo da admissão; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE payroll_employments
            DROP CONSTRAINT "CK_payroll_employments_external_status",
            DROP COLUMN "ExternalStatus",
            DROP COLUMN "ExternalVersion",
            DROP COLUMN "ExternalReference";
        """);
}

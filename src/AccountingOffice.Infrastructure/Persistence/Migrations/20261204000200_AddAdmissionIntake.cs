using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261204000200_AddAdmissionIntake")]
public sealed class AddAdmissionIntake : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE service_requests
            ADD COLUMN "AdmissionWorkerName" varchar(180) NULL,
            ADD COLUMN "AdmissionJobTitle" varchar(150) NULL,
            ADD COLUMN "AdmissionExpectedStartDate" date NULL;
        ALTER TABLE service_requests ADD CONSTRAINT "CK_service_requests_admission_intake" CHECK (
            ("AdmissionWorkerName" IS NULL AND "AdmissionJobTitle" IS NULL AND "AdmissionExpectedStartDate" IS NULL)
            OR ("Kind" IS NOT NULL AND "Kind" = 'PayrollAdmission'
                AND "AdmissionWorkerName" IS NOT NULL AND length(btrim("AdmissionWorkerName")) > 0
                AND "AdmissionJobTitle" IS NOT NULL AND length(btrim("AdmissionJobTitle")) > 0
                AND "AdmissionExpectedStartDate" IS NOT NULL));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE service_requests IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM service_requests WHERE "AdmissionWorkerName" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve os dados estruturados de admissão; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE service_requests
            DROP CONSTRAINT "CK_service_requests_admission_intake",
            DROP COLUMN "AdmissionWorkerName",
            DROP COLUMN "AdmissionJobTitle",
            DROP COLUMN "AdmissionExpectedStartDate";
        """);
}

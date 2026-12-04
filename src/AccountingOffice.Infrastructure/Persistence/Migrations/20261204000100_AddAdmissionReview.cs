using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261204000100_AddAdmissionReview")]
public sealed class AddAdmissionReview : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE service_requests ADD COLUMN "AdmissionReviewedItems" integer NOT NULL DEFAULT 0;
        ALTER TABLE service_requests ADD CONSTRAINT "CK_service_requests_admission_review" CHECK (
            "AdmissionReviewedItems" = 0 OR
            ("Kind" IS NOT NULL AND "Kind" = 'PayrollAdmission' AND "AdmissionReviewedItems" BETWEEN 1 AND 15));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE service_requests IN ACCESS EXCLUSIVE MODE;
        LOCK TABLE service_request_activities IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM service_requests WHERE "AdmissionReviewedItems" <> 0)
                OR EXISTS (SELECT 1 FROM service_request_activities WHERE "Type" = 'AdmissionReviewed') THEN
                RAISE EXCEPTION 'Preserve o histórico de conferências de admissão; use correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE service_requests DROP COLUMN "AdmissionReviewedItems";
        """);
}

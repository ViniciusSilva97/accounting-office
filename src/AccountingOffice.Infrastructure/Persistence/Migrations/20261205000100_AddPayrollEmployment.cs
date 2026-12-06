using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261205000100_AddPayrollEmployment")]
public sealed class AddPayrollEmployment : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE service_requests ADD CONSTRAINT "AK_service_requests_ClientId_Id" UNIQUE ("ClientId", "Id");
        CREATE TABLE payroll_workers (
            "ClientId" uuid NOT NULL,
            "Id" uuid NOT NULL,
            "Name" varchar(180) NOT NULL,
            CONSTRAINT "PK_payroll_workers" PRIMARY KEY ("ClientId", "Id"),
            CONSTRAINT "FK_payroll_workers_client" FOREIGN KEY ("ClientId") REFERENCES clients ("Id") ON DELETE RESTRICT
        );
        CREATE TABLE payroll_employments (
            "RequestId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "WorkerId" uuid NOT NULL,
            "JobTitle" varchar(150) NOT NULL,
            "ExpectedStartDate" date NOT NULL,
            CONSTRAINT "PK_payroll_employments" PRIMARY KEY ("RequestId"),
            CONSTRAINT "FK_payroll_employments_request" FOREIGN KEY ("ClientId", "RequestId")
                REFERENCES service_requests ("ClientId", "Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_payroll_employments_worker" FOREIGN KEY ("ClientId", "WorkerId")
                REFERENCES payroll_workers ("ClientId", "Id") ON DELETE RESTRICT
        );
        CREATE INDEX "IX_payroll_employments_ClientId_RequestId" ON payroll_employments ("ClientId", "RequestId");
        CREATE INDEX "IX_payroll_employments_ClientId_WorkerId" ON payroll_employments ("ClientId", "WorkerId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE service_requests, payroll_employments, payroll_workers IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM payroll_workers) OR EXISTS (SELECT 1 FROM payroll_employments) THEN
                RAISE EXCEPTION 'Preserve os trabalhadores e vínculos; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE payroll_employments;
        DROP TABLE payroll_workers;
        ALTER TABLE service_requests DROP CONSTRAINT "AK_service_requests_ClientId_Id";
        """);
}

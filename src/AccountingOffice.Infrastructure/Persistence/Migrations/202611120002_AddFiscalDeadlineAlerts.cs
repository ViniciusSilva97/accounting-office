using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611120002_AddFiscalDeadlineAlerts")]
public sealed class AddFiscalDeadlineAlerts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE internal_notifications ADD COLUMN "FiscalPeriod" date;
        ALTER TABLE internal_notifications ADD COLUMN "FiscalDueDate" date;
        CREATE UNIQUE INDEX "IX_internal_notifications_fiscal_deadline"
            ON internal_notifications ("OfficeId", "RecipientId", "ReferenceId", "Type", "FiscalDueDate")
            WHERE "FiscalDueDate" IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM internal_notifications WHERE "Type" IN ('FiscalRoutineDueToday', 'FiscalRoutineOverdue');
        DROP INDEX "IX_internal_notifications_fiscal_deadline";
        ALTER TABLE internal_notifications DROP COLUMN "FiscalPeriod";
        ALTER TABLE internal_notifications DROP COLUMN "FiscalDueDate";
        """);
}

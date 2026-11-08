using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202611080001_AddFiscalChecklistTitles")]
public sealed class AddFiscalChecklistTitles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE offices
            ADD COLUMN "FiscalReviewTitle" varchar(120) NOT NULL DEFAULT 'Conferir documentos recebidos',
            ADD COLUMN "FiscalPendingTitle" varchar(120) NOT NULL DEFAULT 'Resolver pendências e divergências',
            ADD COLUMN "FiscalReleaseTitle" varchar(120) NOT NULL DEFAULT 'Liberar para apuração externa';
        ALTER TABLE fiscal_routines
            ADD COLUMN "ReviewTitle" varchar(120) NOT NULL DEFAULT 'Conferir documentos recebidos',
            ADD COLUMN "PendingTitle" varchar(120) NOT NULL DEFAULT 'Resolver pendências e divergências',
            ADD COLUMN "ReleaseTitle" varchar(120) NOT NULL DEFAULT 'Liberar para apuração externa';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines DROP COLUMN "ReviewTitle", DROP COLUMN "PendingTitle", DROP COLUMN "ReleaseTitle";
        ALTER TABLE offices DROP COLUMN "FiscalReviewTitle", DROP COLUMN "FiscalPendingTitle", DROP COLUMN "FiscalReleaseTitle";
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610230001_AddBusinessFileSearchIndexes")]
public sealed class AddBusinessFileSearchIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_business_files_ClientId_CreatedAt",
            table: "business_files",
            columns: new[] { "ClientId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_business_files_ClientId_DetectedFormat_CreatedAt",
            table: "business_files",
            columns: new[] { "ClientId", "DetectedFormat", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_business_files_ClientId_CreatedAt",
            table: "business_files");

        migrationBuilder.DropIndex(
            name: "IX_business_files_ClientId_DetectedFormat_CreatedAt",
            table: "business_files");
    }
}

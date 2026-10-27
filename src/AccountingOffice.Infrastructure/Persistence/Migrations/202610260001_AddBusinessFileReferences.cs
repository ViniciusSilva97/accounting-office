using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610260001_AddBusinessFileReferences")]
public sealed class AddBusinessFileReferences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "business_file_references",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                BusinessFileId = table.Column<Guid>(type: "uuid", nullable: false),
                Scheme = table.Column<string>(
                    type: "character varying(40)",
                    maxLength: 40,
                    nullable: false),
                ValueHash = table.Column<string>(
                    type: "character varying(64)",
                    maxLength: 64,
                    nullable: false),
                Role = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_business_file_references", item => item.Id);
                table.ForeignKey(
                    name: "FK_business_file_references_business_files_BusinessFileId",
                    column: item => item.BusinessFileId,
                    principalTable: "business_files",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_business_file_references_BusinessFileId_Scheme_ValueHash_Role",
            table: "business_file_references",
            columns: ["BusinessFileId", "Scheme", "ValueHash", "Role"],
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_business_file_references_Scheme_ValueHash_Role",
            table: "business_file_references",
            columns: ["Scheme", "ValueHash", "Role"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "business_file_references");
    }
}

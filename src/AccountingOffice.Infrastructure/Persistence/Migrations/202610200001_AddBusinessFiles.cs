using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610200001_AddBusinessFiles")]
public sealed class AddBusinessFiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "business_files",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                UploadedByKind = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                UploadedById = table.Column<Guid>(type: "uuid", nullable: false),
                StorageKey = table.Column<string>(
                    type: "character varying(500)",
                    maxLength: 500,
                    nullable: false),
                OriginalFileName = table.Column<string>(
                    type: "character varying(255)",
                    maxLength: 255,
                    nullable: false),
                ContentType = table.Column<string>(
                    type: "character varying(100)",
                    maxLength: 100,
                    nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                Sha256 = table.Column<string>(
                    type: "character varying(64)",
                    maxLength: 64,
                    nullable: false),
                Status = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                DetectedFormat = table.Column<string>(
                    type: "character varying(80)",
                    maxLength: 80,
                    nullable: true),
                DetectedLayoutVersion = table.Column<string>(
                    type: "character varying(40)",
                    maxLength: 40,
                    nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_business_files", item => item.Id);
                table.ForeignKey(
                    name: "FK_business_files_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_business_files_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "business_file_analyses",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                BusinessFileId = table.Column<Guid>(type: "uuid", nullable: false),
                HandlerName = table.Column<string>(
                    type: "character varying(120)",
                    maxLength: 120,
                    nullable: false),
                HandlerVersion = table.Column<string>(
                    type: "character varying(40)",
                    maxLength: 40,
                    nullable: false),
                Status = table.Column<string>(
                    type: "character varying(20)",
                    maxLength: 20,
                    nullable: false),
                StartedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: true),
                FailureSummary = table.Column<string>(
                    type: "character varying(1000)",
                    maxLength: 1000,
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_business_file_analyses", item => item.Id);
                table.ForeignKey(
                    name: "FK_business_file_analyses_business_files_BusinessFileId",
                    column: item => item.BusinessFileId,
                    principalTable: "business_files",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "business_file_artifacts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                BusinessFileId = table.Column<Guid>(type: "uuid", nullable: false),
                AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                Type = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                StorageKey = table.Column<string>(
                    type: "character varying(500)",
                    maxLength: 500,
                    nullable: false),
                FileName = table.Column<string>(
                    type: "character varying(255)",
                    maxLength: 255,
                    nullable: false),
                ContentType = table.Column<string>(
                    type: "character varying(100)",
                    maxLength: 100,
                    nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                Sha256 = table.Column<string>(
                    type: "character varying(64)",
                    maxLength: 64,
                    nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(
                    type: "timestamp with time zone",
                    nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_business_file_artifacts", item => item.Id);
                table.ForeignKey(
                    name: "FK_business_file_artifacts_business_file_analyses_AnalysisId",
                    column: item => item.AnalysisId,
                    principalTable: "business_file_analyses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_business_file_artifacts_business_files_BusinessFileId",
                    column: item => item.BusinessFileId,
                    principalTable: "business_files",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "business_file_findings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(
                    type: "character varying(80)",
                    maxLength: 80,
                    nullable: false),
                Severity = table.Column<string>(
                    type: "character varying(30)",
                    maxLength: 30,
                    nullable: false),
                Message = table.Column<string>(
                    type: "character varying(2000)",
                    maxLength: 2000,
                    nullable: false),
                Location = table.Column<string>(
                    type: "character varying(500)",
                    maxLength: 500,
                    nullable: true),
                Suggestion = table.Column<string>(
                    type: "character varying(2000)",
                    maxLength: 2000,
                    nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_business_file_findings", item => item.Id);
                table.ForeignKey(
                    name: "FK_business_file_findings_business_file_analyses_AnalysisId",
                    column: item => item.AnalysisId,
                    principalTable: "business_file_analyses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_business_files_ClientId_Status_UpdatedAt",
            table: "business_files",
            columns: ["ClientId", "Status", "UpdatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_business_files_OfficeId_ClientId_Sha256",
            table: "business_files",
            columns: ["OfficeId", "ClientId", "Sha256"],
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_business_files_StorageKey",
            table: "business_files",
            column: "StorageKey",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_business_file_analyses_BusinessFileId_StartedAt",
            table: "business_file_analyses",
            columns: ["BusinessFileId", "StartedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_business_file_artifacts_AnalysisId",
            table: "business_file_artifacts",
            column: "AnalysisId");
        migrationBuilder.CreateIndex(
            name: "IX_business_file_artifacts_BusinessFileId_CreatedAt",
            table: "business_file_artifacts",
            columns: ["BusinessFileId", "CreatedAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_business_file_artifacts_StorageKey",
            table: "business_file_artifacts",
            column: "StorageKey",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_business_file_findings_AnalysisId_Severity_Code",
            table: "business_file_findings",
            columns: ["AnalysisId", "Severity", "Code"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "business_file_artifacts");
        migrationBuilder.DropTable(name: "business_file_findings");
        migrationBuilder.DropTable(name: "business_file_analyses");
        migrationBuilder.DropTable(name: "business_files");
    }
}


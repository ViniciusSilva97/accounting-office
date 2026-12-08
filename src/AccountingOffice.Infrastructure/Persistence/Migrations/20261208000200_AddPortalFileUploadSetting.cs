using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261208000200_AddPortalFileUploadSetting")]
public sealed class AddPortalFileUploadSetting : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE offices ADD COLUMN "PortalFileUploadEnabled" boolean NOT NULL DEFAULT true;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE offices IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM offices WHERE NOT "PortalFileUploadEnabled") THEN
                RAISE EXCEPTION 'A reversão reabriria o envio de arquivos no portal. Preserve a configuração com uma correção aditiva.';
            END IF;
        END $$;
        ALTER TABLE offices DROP COLUMN "PortalFileUploadEnabled";
        """);
}

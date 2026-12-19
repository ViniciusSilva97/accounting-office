using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261217000100_AddJournalEntryReversals")]
public sealed class AddJournalEntryReversals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE journal_entries ADD COLUMN "ReversesId" uuid NULL;
        ALTER TABLE journal_entries
            ADD CONSTRAINT "FK_journal_entries_original"
                FOREIGN KEY ("ClientId", "Period", "ReversesId")
                REFERENCES journal_entries ("ClientId", "Period", "Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_journal_entries_reversal" CHECK ("ReversesId" <> "Id");
        CREATE UNIQUE INDEX "IX_journal_entries_reversal" ON journal_entries ("ClientId", "Period", "ReversesId")
            WHERE "ReversesId" IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE journal_entries IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM journal_entries WHERE "ReversesId" IS NOT NULL) THEN
                RAISE EXCEPTION 'Preserve os vínculos entre os lançamentos e seus estornos.';
            END IF;
        END $$;
        DROP INDEX "IX_journal_entries_reversal";
        ALTER TABLE journal_entries
            DROP CONSTRAINT "FK_journal_entries_original",
            DROP CONSTRAINT "CK_journal_entries_reversal",
            DROP COLUMN "ReversesId";
        """);
}

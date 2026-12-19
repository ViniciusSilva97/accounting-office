using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261216000200_AddJournalEntries")]
public sealed class AddJournalEntries : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE journal_entries (
            "ClientId" uuid NOT NULL,
            "Period" date NOT NULL,
            "Id" uuid NOT NULL,
            "EntryDate" date NOT NULL,
            "Description" varchar(240) NOT NULL,
            "DebitCode" varchar(24) NOT NULL,
            "CreditCode" varchar(24) NOT NULL,
            "Amount" numeric(14, 2) NOT NULL,
            "EvidenceId" uuid NULL,
            "CreatedById" uuid NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            CONSTRAINT "PK_journal_entries" PRIMARY KEY ("ClientId", "Period", "Id"),
            CONSTRAINT "FK_journal_entries_month" FOREIGN KEY ("ClientId", "Period")
                REFERENCES accounting_months ("ClientId", "Period") ON DELETE RESTRICT,
            CONSTRAINT "FK_journal_entries_debit" FOREIGN KEY ("ClientId", "DebitCode")
                REFERENCES ledger_accounts ("ClientId", "Code") ON DELETE RESTRICT,
            CONSTRAINT "FK_journal_entries_credit" FOREIGN KEY ("ClientId", "CreditCode")
                REFERENCES ledger_accounts ("ClientId", "Code") ON DELETE RESTRICT,
            CONSTRAINT "FK_journal_entries_evidence" FOREIGN KEY ("ClientId", "Period", "EvidenceId")
                REFERENCES accounting_month_evidence ("ClientId", "Period", "Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_journal_entries_actor" FOREIGN KEY ("CreatedById")
                REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_journal_entries_amount" CHECK ("Amount" > 0 AND "Amount" <= 999999999999.99),
            CONSTRAINT "CK_journal_entries_distinct_accounts" CHECK ("DebitCode" <> "CreditCode"),
            CONSTRAINT "CK_journal_entries_period" CHECK ("EntryDate" >= "Period" AND "EntryDate" < "Period" + INTERVAL '1 month')
        );
        CREATE INDEX "IX_journal_entries_ledger" ON journal_entries ("ClientId", "Period", "EntryDate", "Id");
        CREATE INDEX "IX_journal_entries_debit" ON journal_entries ("ClientId", "DebitCode");
        CREATE INDEX "IX_journal_entries_credit" ON journal_entries ("ClientId", "CreditCode");
        CREATE INDEX "IX_journal_entries_evidence" ON journal_entries ("ClientId", "Period", "EvidenceId");
        CREATE INDEX "IX_journal_entries_actor" ON journal_entries ("CreatedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE journal_entries IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM journal_entries) THEN
                RAISE EXCEPTION 'Preserve os lançamentos contábeis registrados.';
            END IF;
        END $$;
        DROP TABLE journal_entries;
        """);
}

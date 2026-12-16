using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261216000100_AddLedgerAccounts")]
public sealed class AddLedgerAccounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE ledger_accounts (
            "ClientId" uuid NOT NULL,
            "Code" varchar(24) NOT NULL,
            "Name" varchar(120) NOT NULL,
            "Group" integer NOT NULL,
            "IsActive" boolean NOT NULL,
            "CreatedById" uuid NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            CONSTRAINT "PK_ledger_accounts" PRIMARY KEY ("ClientId", "Code"),
            CONSTRAINT "FK_ledger_accounts_clients_ClientId"
                FOREIGN KEY ("ClientId") REFERENCES clients ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_ledger_accounts_team_members_CreatedById"
                FOREIGN KEY ("CreatedById") REFERENCES team_members ("Id") ON DELETE RESTRICT,
            CONSTRAINT "CK_ledger_accounts_group" CHECK ("Group" BETWEEN 1 AND 5),
            CONSTRAINT "CK_ledger_accounts_code" CHECK ("Code" ~ '^[0-9]+([.][0-9]+)*$')
        );
        CREATE INDEX "IX_ledger_accounts_CreatedById" ON ledger_accounts ("CreatedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        LOCK TABLE ledger_accounts IN ACCESS EXCLUSIVE MODE;
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM ledger_accounts) THEN
                RAISE EXCEPTION 'Preserve os planos de contas cadastrados; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE ledger_accounts;
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261119000100_AddFiscalRecurrences")]
public sealed class AddFiscalRecurrences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fiscal_routines ADD CONSTRAINT "AK_fiscal_routines_Id_OfficeId_ClientId" UNIQUE ("Id", "OfficeId", "ClientId");
        CREATE TABLE fiscal_recurrences (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL REFERENCES offices("Id") ON DELETE RESTRICT,
            "ClientId" uuid NOT NULL REFERENCES clients("Id") ON DELETE RESTRICT,
            "Mode" varchar(12) NOT NULL DEFAULT 'Assisted' CHECK ("Mode" = 'Assisted'),
            "Version" integer NOT NULL CHECK ("Version" > 0),
            "NextPeriod" date NOT NULL CHECK (EXTRACT(DAY FROM "NextPeriod") = 1 AND "NextPeriod" > DATE '0001-01-01'),
            "ResponsibleId" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "TemplateRevisionId" uuid NULL,
            "Status" varchar(20) NOT NULL CHECK ("Status" IN ('Paused','Active','NeedsReview')),
            "Failure" varchar(40) NOT NULL CHECK ("Failure" IN ('None','ClientUnavailable','ResponsibleUnavailable','ModelChanged')),
            "UpdatedById" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "UpdatedAt" timestamptz NOT NULL,
            CONSTRAINT "AK_fiscal_recurrences_Id_OfficeId_ClientId" UNIQUE ("Id", "OfficeId", "ClientId"),
            CONSTRAINT "FK_fiscal_recurrences_template" FOREIGN KEY ("OfficeId", "TemplateRevisionId")
                REFERENCES fiscal_template_revisions("OfficeId", "Id") ON DELETE RESTRICT,
            CHECK (("Status" = 'NeedsReview' AND "Failure" <> 'None') OR ("Status" <> 'NeedsReview' AND "Failure" = 'None'))
        );
        CREATE UNIQUE INDEX "IX_fiscal_recurrences_OfficeId_ClientId" ON fiscal_recurrences ("OfficeId", "ClientId");
        CREATE INDEX "IX_fiscal_recurrences_ClientId" ON fiscal_recurrences ("ClientId");
        CREATE INDEX "IX_fiscal_recurrences_OfficeId_TemplateRevisionId" ON fiscal_recurrences ("OfficeId", "TemplateRevisionId");
        CREATE INDEX "IX_fiscal_recurrences_ResponsibleId" ON fiscal_recurrences ("ResponsibleId");
        CREATE INDEX "IX_fiscal_recurrences_UpdatedById" ON fiscal_recurrences ("UpdatedById");
        CREATE TABLE fiscal_recurrence_runs (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "RecurrenceId" uuid NOT NULL,
            "ControlVersion" integer NOT NULL CHECK ("ControlVersion" > 0),
            "Period" date NOT NULL CHECK (EXTRACT(DAY FROM "Period") = 1),
            "ResponsibleId" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "ExecutedById" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "Outcome" varchar(20) NOT NULL CHECK ("Outcome" IN ('Created','Existing','Blocked')),
            "Failure" varchar(40) NOT NULL CHECK ("Failure" IN ('None','ClientUnavailable','ResponsibleUnavailable','ModelChanged')),
            "RoutineId" uuid NULL,
            "RecordedAt" timestamptz NOT NULL,
            FOREIGN KEY ("RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_recurrences("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("RoutineId", "OfficeId", "ClientId") REFERENCES fiscal_routines("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            CHECK (("Outcome" = 'Blocked' AND "RoutineId" IS NULL AND "Failure" <> 'None')
                OR ("Outcome" <> 'Blocked' AND "RoutineId" IS NOT NULL AND "Failure" = 'None'))
        );
        CREATE UNIQUE INDEX "IX_fiscal_recurrence_runs_RecurrenceId_ControlVersion" ON fiscal_recurrence_runs ("RecurrenceId", "ControlVersion");
        CREATE INDEX "IX_fiscal_recurrence_runs_RoutineId_OfficeId_ClientId" ON fiscal_recurrence_runs ("RoutineId", "OfficeId", "ClientId");
        CREATE INDEX "IX_fiscal_recurrence_runs_ResponsibleId" ON fiscal_recurrence_runs ("ResponsibleId");
        CREATE INDEX "IX_fiscal_recurrence_runs_ExecutedById" ON fiscal_recurrence_runs ("ExecutedById");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_recurrences) OR EXISTS (SELECT 1 FROM fiscal_recurrence_runs) THEN
                RAISE EXCEPTION 'Preserve a configuração e os recibos da recorrência; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_recurrence_runs;
        DROP TABLE fiscal_recurrences;
        ALTER TABLE fiscal_routines DROP CONSTRAINT "AK_fiscal_routines_Id_OfficeId_ClientId";
        """);
}

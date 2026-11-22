using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261122000100_AddFiscalAutomation")]
public sealed class AddFiscalAutomation : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
        ALTER TABLE fiscal_recurrences ADD COLUMN "LastChangeWasAutomatic" boolean NOT NULL DEFAULT false;
        CREATE TABLE fiscal_automation_authorizations (
            "Id" uuid PRIMARY KEY, "OfficeId" uuid NOT NULL, "ClientId" uuid NOT NULL, "RecurrenceId" uuid NOT NULL,
            "PreparationId" uuid NOT NULL, "AuthorizedById" uuid NOT NULL, "ResponsibleId" uuid NOT NULL,
            "TemplateRevisionId" uuid NULL, "ChecklistRevisionId" uuid NULL,
            "Timezone" varchar(100) NOT NULL, "Policy" varchar(40) NOT NULL CHECK ("Policy" = 'monthly-generation-v1'),
            "FirstPeriod" date NOT NULL CHECK (EXTRACT(DAY FROM "FirstPeriod") = 1), "InitialControlVersion" integer NOT NULL CHECK ("InitialControlVersion" > 0),
            "Day" integer NOT NULL CHECK ("Day" BETWEEN 1 AND 28), "Hour" integer NOT NULL CHECK ("Hour" BETWEEN 0 AND 23),
            "Minute" integer NOT NULL CHECK ("Minute" BETWEEN 0 AND 59), "MaximumOverdueMonths" integer NOT NULL CHECK ("MaximumOverdueMonths" BETWEEN 0 AND 2),
            "Reason" varchar(500) NOT NULL CHECK (length(btrim("Reason")) > 0), "RecordedAt" timestamptz NOT NULL,
            UNIQUE ("Id", "RecurrenceId", "OfficeId", "ClientId"),
            FOREIGN KEY ("RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_recurrences("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("PreparationId", "RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_automation_approvals("Id", "RecurrenceId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("AuthorizedById", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("ResponsibleId", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("OfficeId", "TemplateRevisionId") REFERENCES fiscal_template_revisions("OfficeId", "Id") ON DELETE RESTRICT,
            FOREIGN KEY ("OfficeId", "ChecklistRevisionId") REFERENCES fiscal_checklist_revisions("OfficeId", "Id") ON DELETE RESTRICT,
            CHECK ("TemplateRevisionId" IS NULL OR "ChecklistRevisionId" IS NULL)
        );
        CREATE TABLE fiscal_automation_policies (
            "Id" uuid PRIMARY KEY, "OfficeId" uuid NOT NULL, "ClientId" uuid NOT NULL, "RecurrenceId" uuid NOT NULL UNIQUE, "AuthorizationId" uuid NOT NULL,
            "Version" integer NOT NULL CHECK ("Version" > 0), "ExpectedControlVersion" integer NOT NULL CHECK ("ExpectedControlVersion" > 0),
            "Status" varchar(20) NOT NULL CHECK ("Status" IN ('Active','Paused','Processing','NeedsReview','Failed')),
            "Failure" varchar(40) NOT NULL CHECK ("Failure" IN ('None','ConfigurationChanged','PreparationChanged','ActorUnavailable','ResponsibleUnavailable','ClientUnavailable','OfficeUnavailable','SourceChanged','TimezoneChanged','BacklogExceeded','TechnicalFailure','LeaseExpired','PeriodLimit')), "NextDueAt" timestamptz NOT NULL, "NextAttemptAt" timestamptz NULL,
            "LastAttemptAt" timestamptz NULL, "LastCompletedAt" timestamptz NULL, "LeaseUntil" timestamptz NULL,
            "AttemptId" uuid NULL, "Attempts" integer NOT NULL CHECK ("Attempts" BETWEEN 0 AND 3),
            UNIQUE ("Id", "RecurrenceId", "OfficeId", "ClientId"),
            FOREIGN KEY ("RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_recurrences("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("AuthorizationId", "RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_automation_authorizations("Id", "RecurrenceId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            CHECK (("Status" = 'Processing' AND "LeaseUntil" IS NOT NULL AND "AttemptId" IS NOT NULL) OR ("Status" <> 'Processing' AND "LeaseUntil" IS NULL AND "AttemptId" IS NULL))
        );
        CREATE TABLE fiscal_automation_attempts (
            "Id" uuid PRIMARY KEY, "OfficeId" uuid NOT NULL, "ClientId" uuid NOT NULL, "RecurrenceId" uuid NOT NULL,
            "PolicyId" uuid NOT NULL, "AuthorizationId" uuid NOT NULL, "ControlVersion" integer NOT NULL CHECK ("ControlVersion" > 0),
            "Period" date NOT NULL CHECK (EXTRACT(DAY FROM "Period") = 1), "Number" integer NOT NULL CHECK ("Number" BETWEEN 1 AND 3), "StartedAt" timestamptz NOT NULL,
            UNIQUE ("Id", "PolicyId", "AuthorizationId", "RecurrenceId", "OfficeId", "ClientId"),
            FOREIGN KEY ("PolicyId", "RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_automation_policies("Id", "RecurrenceId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("AuthorizationId", "RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_automation_authorizations("Id", "RecurrenceId", "OfficeId", "ClientId") ON DELETE RESTRICT
        );
        CREATE TABLE fiscal_automation_runs (
            "Id" uuid PRIMARY KEY, "OfficeId" uuid NOT NULL, "ClientId" uuid NOT NULL, "RecurrenceId" uuid NOT NULL,
            "PolicyId" uuid NOT NULL, "AuthorizationId" uuid NOT NULL, "AttemptId" uuid NOT NULL UNIQUE,
            "Executor" varchar(40) NOT NULL CHECK ("Executor" = 'fiscal-monthly-v1'), "ControlVersion" integer NOT NULL CHECK ("ControlVersion" > 0),
            "Period" date NOT NULL, "Outcome" varchar(20) NOT NULL CHECK ("Outcome" IN ('Created','Existing','Blocked','TechnicalFailure','LeaseExpired')),
            "Failure" varchar(40) NOT NULL CHECK ("Failure" IN ('None','ConfigurationChanged','PreparationChanged','ActorUnavailable','ResponsibleUnavailable','ClientUnavailable','OfficeUnavailable','SourceChanged','TimezoneChanged','BacklogExceeded','TechnicalFailure','LeaseExpired','PeriodLimit')), "RoutineId" uuid NULL, "RecordedAt" timestamptz NOT NULL,
            FOREIGN KEY ("AttemptId", "PolicyId", "AuthorizationId", "RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_automation_attempts("Id", "PolicyId", "AuthorizationId", "RecurrenceId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("RoutineId", "OfficeId", "ClientId") REFERENCES fiscal_routines("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            CHECK (("Outcome" IN ('Created','Existing') AND "RoutineId" IS NOT NULL AND "Failure" = 'None') OR ("Outcome" NOT IN ('Created','Existing') AND "RoutineId" IS NULL AND "Failure" <> 'None'))
        );
        CREATE UNIQUE INDEX "IX_fiscal_automation_success" ON fiscal_automation_runs ("PolicyId", "ControlVersion") WHERE "Outcome" IN ('Created','Existing');
        CREATE INDEX "IX_fiscal_automation_due" ON fiscal_automation_policies ("Status", "NextDueAt");
        CREATE INDEX "IX_fiscal_automation_history" ON fiscal_automation_runs ("PolicyId", "RecordedAt");
        """);
    protected override void Down(MigrationBuilder m) => m.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_automation_authorizations) OR EXISTS (SELECT 1 FROM fiscal_automation_policies) THEN
                RAISE EXCEPTION 'Preserve as autorizações e execuções da automação; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_automation_runs;
        DROP TABLE fiscal_automation_attempts;
        DROP TABLE fiscal_automation_policies;
        DROP TABLE fiscal_automation_authorizations;
        ALTER TABLE fiscal_recurrences DROP COLUMN "LastChangeWasAutomatic";
        """);
}

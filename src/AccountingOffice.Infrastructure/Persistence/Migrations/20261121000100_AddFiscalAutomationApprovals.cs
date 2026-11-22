using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261121000100_AddFiscalAutomationApprovals")]
public sealed class AddFiscalAutomationApprovals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE UNIQUE INDEX "IX_fiscal_checklist_revisions_approval_scope" ON fiscal_checklist_revisions ("OfficeId", "Id");
        CREATE TABLE fiscal_automation_approvals (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "RecurrenceId" uuid NOT NULL,
            "Sequence" integer NOT NULL CHECK ("Sequence" > 0),
            "PreviousId" uuid NULL,
            "Decision" varchar(12) NOT NULL CHECK ("Decision" IN ('Approved','Revoked')),
            "ControlVersion" integer NOT NULL CHECK ("ControlVersion" > 0),
            "FirstPeriod" date NOT NULL CHECK (EXTRACT(DAY FROM "FirstPeriod") = 1),
            "ResponsibleId" uuid NOT NULL,
            "TemplateRevisionId" uuid NULL,
            "ChecklistRevisionId" uuid NULL,
            "Timezone" varchar(100) NOT NULL CHECK (length(btrim("Timezone")) > 0),
            "Policy" varchar(40) NOT NULL CHECK ("Policy" = 'monthly-preparation-v1'),
            "ActorId" uuid NOT NULL,
            "Reason" varchar(500) NOT NULL CHECK (length(btrim("Reason")) > 0),
            "RecordedAt" timestamptz NOT NULL,
            CONSTRAINT "AK_fiscal_automation_approvals_scope" UNIQUE ("Id", "RecurrenceId", "OfficeId", "ClientId"),
            FOREIGN KEY ("RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_recurrences("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("PreviousId", "RecurrenceId", "OfficeId", "ClientId") REFERENCES fiscal_automation_approvals("Id", "RecurrenceId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("ActorId", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("ResponsibleId", "OfficeId") REFERENCES team_members("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("OfficeId", "TemplateRevisionId") REFERENCES fiscal_template_revisions("OfficeId", "Id") ON DELETE RESTRICT,
            FOREIGN KEY ("OfficeId", "ChecklistRevisionId") REFERENCES fiscal_checklist_revisions("OfficeId", "Id") ON DELETE RESTRICT,
            CHECK ("TemplateRevisionId" IS NULL OR "ChecklistRevisionId" IS NULL),
            CHECK (("Sequence" = 1 AND "PreviousId" IS NULL AND "Decision" = 'Approved') OR ("Sequence" > 1 AND "PreviousId" IS NOT NULL))
        );
        CREATE UNIQUE INDEX "IX_fiscal_automation_approvals_RecurrenceId_Sequence" ON fiscal_automation_approvals ("RecurrenceId", "Sequence");
        CREATE INDEX "IX_fiscal_automation_approvals_previous" ON fiscal_automation_approvals ("PreviousId", "RecurrenceId", "OfficeId", "ClientId");
        CREATE INDEX "IX_fiscal_automation_approvals_actor" ON fiscal_automation_approvals ("ActorId", "OfficeId");
        CREATE INDEX "IX_fiscal_automation_approvals_responsible" ON fiscal_automation_approvals ("ResponsibleId", "OfficeId");
        CREATE INDEX "IX_fiscal_automation_approvals_template" ON fiscal_automation_approvals ("OfficeId", "TemplateRevisionId");
        CREATE INDEX "IX_fiscal_automation_approvals_checklist" ON fiscal_automation_approvals ("OfficeId", "ChecklistRevisionId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM fiscal_automation_approvals) THEN
                RAISE EXCEPTION 'Preserve as decisões da autorização automática; use correção aditiva.';
            END IF;
        END $$;
        DROP TABLE fiscal_automation_approvals;
        DROP INDEX "IX_fiscal_checklist_revisions_approval_scope";
        """);
}

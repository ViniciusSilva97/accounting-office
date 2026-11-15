using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261115000100_AddAppointmentParticipants")]
public sealed class AddAppointmentParticipants : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE UNIQUE INDEX "IX_appointments_participant_scope" ON appointments ("Id", "OfficeId", "ClientId");
        CREATE UNIQUE INDEX "IX_client_contacts_participant_scope" ON client_contacts ("Id", "ClientId");
        CREATE UNIQUE INDEX "IX_team_members_participant_scope" ON team_members ("Id", "OfficeId");
        CREATE TABLE appointment_participants (
            "Id" uuid PRIMARY KEY,
            "AppointmentId" uuid NOT NULL,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "Kind" varchar(20) NOT NULL,
            "ContactId" uuid,
            "MemberId" uuid,
            "InvitedById" uuid NOT NULL,
            "InvitedAt" timestamptz NOT NULL,
            "AcceptedAt" timestamptz,
            "AdmittedAt" timestamptz,
            "AdmittedById" uuid,
            "RevokedAt" timestamptz,
            "RevokedById" uuid,
            FOREIGN KEY ("AppointmentId", "OfficeId", "ClientId") REFERENCES appointments ("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("ContactId", "ClientId") REFERENCES client_contacts ("Id", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("MemberId", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("InvitedById", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("AdmittedById", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("RevokedById", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            CONSTRAINT "CK_appointment_participants_kind" CHECK (
                ("Kind" = 'ClientContact' AND "ContactId" IS NOT NULL AND "MemberId" IS NULL)
                OR ("Kind" = 'OfficeMember' AND "MemberId" IS NOT NULL AND "ContactId" IS NULL)),
            CONSTRAINT "CK_appointment_participants_accept" CHECK ("AcceptedAt" IS NULL OR "AcceptedAt" >= "InvitedAt"),
            CONSTRAINT "CK_appointment_participants_admit" CHECK (
                ("AdmittedAt" IS NULL AND "AdmittedById" IS NULL)
                OR ("AdmittedAt" IS NOT NULL AND "AdmittedById" IS NOT NULL AND "AcceptedAt" IS NOT NULL AND "AdmittedAt" >= "AcceptedAt")),
            CONSTRAINT "CK_appointment_participants_revoke" CHECK (
                ("RevokedAt" IS NULL AND "RevokedById" IS NULL)
                OR ("RevokedAt" IS NOT NULL AND "RevokedById" IS NOT NULL
                    AND "RevokedAt" >= greatest("InvitedAt", "AcceptedAt", "AdmittedAt")))
        );
        CREATE UNIQUE INDEX "IX_appointment_participants_AppointmentId_ContactId"
            ON appointment_participants ("AppointmentId", "ContactId") WHERE "RevokedAt" IS NULL AND "ContactId" IS NOT NULL;
        CREATE UNIQUE INDEX "IX_appointment_participants_AppointmentId_MemberId"
            ON appointment_participants ("AppointmentId", "MemberId") WHERE "RevokedAt" IS NULL AND "MemberId" IS NOT NULL;
        CREATE INDEX "IX_appointment_participants_ContactId" ON appointment_participants ("ContactId");
        CREATE INDEX "IX_appointment_participants_MemberId" ON appointment_participants ("MemberId");
        CREATE TABLE appointment_participant_activities (
            "Id" uuid PRIMARY KEY,
            "ParticipantId" uuid NOT NULL REFERENCES appointment_participants("Id") ON DELETE RESTRICT,
            "Type" varchar(20) NOT NULL CHECK ("Type" IN ('Invited', 'Accepted', 'Admitted', 'Revoked')),
            "MemberId" uuid REFERENCES team_members("Id") ON DELETE RESTRICT,
            "ContactId" uuid REFERENCES client_contacts("Id") ON DELETE RESTRICT,
            "OccurredAt" timestamptz NOT NULL,
            CONSTRAINT "CK_appointment_participant_activities_actor" CHECK (
                ("MemberId" IS NOT NULL AND "ContactId" IS NULL)
                OR ("MemberId" IS NULL AND "ContactId" IS NOT NULL AND "Type" = 'Accepted'))
        );
        CREATE UNIQUE INDEX "IX_appointment_participant_activities_ParticipantId_Type"
            ON appointment_participant_activities ("ParticipantId", "Type");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE appointment_participant_activities;
        DROP TABLE appointment_participants;
        DROP INDEX "IX_appointments_participant_scope";
        DROP INDEX "IX_client_contacts_participant_scope";
        DROP INDEX "IX_team_members_participant_scope";
        """);
}

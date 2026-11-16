using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261116000100_AddRecordingConsents")]
public sealed class AddRecordingConsents : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE UNIQUE INDEX "IX_appointment_participants_recording_scope" ON appointment_participants ("Id", "AppointmentId", "OfficeId", "ClientId");
        CREATE TABLE appointment_recording_consents (
            "Id" uuid PRIMARY KEY,
            "AppointmentId" uuid NOT NULL,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "RequestedById" uuid NOT NULL,
            "RequestedAt" timestamptz NOT NULL,
            "ExpiresAt" timestamptz NOT NULL CHECK ("ExpiresAt" > "RequestedAt"),
            "PolicyVersion" varchar(80) NOT NULL,
            "PolicyText" varchar(2000) NOT NULL,
            "RosterKey" varchar(1024) NOT NULL,
            "State" varchar(20) NOT NULL CHECK ("State" IN ('Pending', 'Confirmed', 'Cancelled')),
            "ConfirmedAt" timestamptz CHECK ("ConfirmedAt" >= "RequestedAt" AND "ConfirmedAt" < "ExpiresAt"),
            "CancelledAt" timestamptz CHECK ("CancelledAt" >= "RequestedAt"),
            "Cancellation" varchar(30) CHECK ("Cancellation" IN ('ParticipantDeclined', 'ParticipantsChanged', 'AppointmentFinished')),
            "CancelledMemberId" uuid,
            "CancelledContactId" uuid,
            FOREIGN KEY ("AppointmentId", "OfficeId", "ClientId") REFERENCES appointments ("Id", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("RequestedById", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("CancelledMemberId", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("CancelledContactId", "ClientId") REFERENCES client_contacts ("Id", "ClientId") ON DELETE RESTRICT,
            CHECK (("State" = 'Cancelled' AND "CancelledAt" IS NOT NULL AND "Cancellation" IS NOT NULL)
                OR ("State" <> 'Cancelled' AND "CancelledAt" IS NULL AND "Cancellation" IS NULL AND "CancelledMemberId" IS NULL AND "CancelledContactId" IS NULL)),
            CHECK ("State" <> 'Confirmed' OR "ConfirmedAt" IS NOT NULL),
            CHECK ("State" <> 'Pending' OR "ConfirmedAt" IS NULL),
            CHECK (("Cancellation" = 'ParticipantDeclined' AND (("CancelledMemberId" IS NOT NULL AND "CancelledContactId" IS NULL)
                OR ("CancelledMemberId" IS NULL AND "CancelledContactId" IS NOT NULL)))
                OR ("Cancellation" IS DISTINCT FROM 'ParticipantDeclined' AND "CancelledMemberId" IS NULL AND "CancelledContactId" IS NULL))
        );
        CREATE UNIQUE INDEX "IX_appointment_recording_consents_AppointmentId" ON appointment_recording_consents ("AppointmentId") WHERE "State" <> 'Cancelled';
        CREATE UNIQUE INDEX "IX_appointment_recording_consents_scope" ON appointment_recording_consents ("Id", "AppointmentId", "OfficeId", "ClientId");
        CREATE TABLE appointment_recording_confirmations (
            "Id" uuid PRIMARY KEY,
            "RequestId" uuid NOT NULL,
            "AppointmentId" uuid NOT NULL,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "Kind" varchar(20) NOT NULL,
            "MemberId" uuid,
            "ContactId" uuid,
            "InvitationId" uuid,
            "Name" varchar(180) NOT NULL,
            "ConfirmedAt" timestamptz,
            FOREIGN KEY ("RequestId", "AppointmentId", "OfficeId", "ClientId") REFERENCES appointment_recording_consents ("Id", "AppointmentId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("MemberId", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            FOREIGN KEY ("ContactId", "ClientId") REFERENCES client_contacts ("Id", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("InvitationId", "AppointmentId", "OfficeId", "ClientId") REFERENCES appointment_participants ("Id", "AppointmentId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            CHECK (("Kind" = 'OfficeMember' AND "MemberId" IS NOT NULL AND "ContactId" IS NULL)
                OR ("Kind" = 'ClientContact' AND "ContactId" IS NOT NULL AND "MemberId" IS NULL))
        );
        CREATE UNIQUE INDEX "IX_recording_confirmation_member" ON appointment_recording_confirmations ("RequestId", "MemberId") WHERE "MemberId" IS NOT NULL;
        CREATE UNIQUE INDEX "IX_recording_confirmation_contact" ON appointment_recording_confirmations ("RequestId", "ContactId") WHERE "ContactId" IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE appointment_recording_confirmations;
        DROP TABLE appointment_recording_consents;
        DROP INDEX "IX_appointment_participants_recording_scope";
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261114000500_AddAppointmentRequests")]
public sealed class AddAppointmentRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE appointments (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL REFERENCES offices("Id") ON DELETE RESTRICT,
            "ClientId" uuid NOT NULL REFERENCES clients("Id") ON DELETE RESTRICT,
            "RequestedById" uuid NOT NULL REFERENCES client_contacts("Id") ON DELETE RESTRICT,
            "ConversationId" uuid NOT NULL REFERENCES support_conversations("Id") ON DELETE RESTRICT,
            "StartsAt" timestamptz NOT NULL,
            "EndsAt" timestamptz NOT NULL,
            "RequestedAt" timestamptz NOT NULL,
            "Status" varchar(20) NOT NULL,
            "AssigneeId" uuid REFERENCES team_members("Id") ON DELETE RESTRICT,
            "ConfirmedById" uuid REFERENCES team_members("Id") ON DELETE RESTRICT,
            "ConfirmedAt" timestamptz,
            "CancelledById" uuid,
            "CancelledByKind" varchar(20),
            "CancelledAt" timestamptz,
            CONSTRAINT "CK_appointments_interval" CHECK ("EndsAt" = "StartsAt" + interval '30 minutes' AND "RequestedAt" < "StartsAt"),
            CONSTRAINT "CK_appointments_status" CHECK ("Status" IN ('Pending', 'Confirmed', 'Cancelled')),
            CONSTRAINT "CK_appointments_confirmation" CHECK (
                ("ConfirmedAt" IS NULL AND "ConfirmedById" IS NULL AND "AssigneeId" IS NULL AND "Status" <> 'Confirmed')
                OR ("ConfirmedAt" IS NOT NULL AND "ConfirmedById" IS NOT NULL AND "AssigneeId" IS NOT NULL AND "Status" <> 'Pending')),
            CONSTRAINT "CK_appointments_cancellation" CHECK (
                ("Status" <> 'Cancelled' AND "CancelledAt" IS NULL AND "CancelledById" IS NULL AND "CancelledByKind" IS NULL)
                OR ("Status" = 'Cancelled' AND "CancelledAt" IS NOT NULL AND "CancelledById" IS NOT NULL
                    AND "CancelledByKind" IS NOT NULL AND "CancelledByKind" IN ('ClientContact', 'OfficeMember')))
        );
        CREATE INDEX "IX_appointments_OfficeId_ClientId_StartsAt" ON appointments ("OfficeId", "ClientId", "StartsAt");
        CREATE INDEX "IX_appointments_AssigneeId_Status_StartsAt" ON appointments ("AssigneeId", "Status", "StartsAt");
        CREATE INDEX "IX_appointments_RequestedById" ON appointments ("RequestedById");
        CREATE INDEX "IX_appointments_ConversationId" ON appointments ("ConversationId");
        CREATE INDEX "IX_appointments_ConfirmedById" ON appointments ("ConfirmedById");
        CREATE TABLE appointment_activities (
            "Id" uuid PRIMARY KEY,
            "AppointmentId" uuid NOT NULL REFERENCES appointments("Id") ON DELETE RESTRICT,
            "MemberId" uuid REFERENCES team_members("Id") ON DELETE RESTRICT,
            "ContactId" uuid REFERENCES client_contacts("Id") ON DELETE RESTRICT,
            "Type" varchar(20) NOT NULL CHECK ("Type" IN ('Requested', 'Confirmed', 'Cancelled')),
            "OccurredAt" timestamptz NOT NULL,
            CONSTRAINT "CK_appointment_activities_actor" CHECK (("MemberId" IS NULL) <> ("ContactId" IS NULL)),
            CONSTRAINT "CK_appointment_activities_type_actor" CHECK (
                ("Type" <> 'Requested' OR "ContactId" IS NOT NULL) AND ("Type" <> 'Confirmed' OR "MemberId" IS NOT NULL))
        );
        CREATE UNIQUE INDEX "IX_appointment_activities_AppointmentId_Type" ON appointment_activities ("AppointmentId", "Type");
        CREATE INDEX "IX_appointment_activities_MemberId" ON appointment_activities ("MemberId");
        CREATE INDEX "IX_appointment_activities_ContactId" ON appointment_activities ("ContactId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE appointment_activities;
        DROP TABLE appointments;
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261116000200_AddRecordingCaptures")]
public sealed class AddRecordingCaptures : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE appointment_recording_captures (
            "Id" uuid PRIMARY KEY,
            "ConsentId" uuid NOT NULL,
            "AppointmentId" uuid NOT NULL,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "RecorderUserId" uuid NOT NULL REFERENCES identity_users("Id") ON DELETE RESTRICT,
            "RecorderMemberId" uuid NOT NULL,
            "ConnectionId" varchar(128) NOT NULL,
            "PresenceVersion" varchar(64) NOT NULL,
            "Guards" varchar(12000) NOT NULL,
            "StartedAt" timestamptz NOT NULL,
            "EndsAt" timestamptz NOT NULL CHECK ("EndsAt" > "StartedAt"),
            "State" varchar(30) NOT NULL CHECK ("State" IN ('Capturing','Closing','AwaitingValidation','Interrupted')),
            "LeaseUntil" timestamptz NOT NULL,
            "SealedAt" timestamptz,
            "UploadUntil" timestamptz,
            "CompletedAt" timestamptz,
            "InterruptedAt" timestamptz,
            "Chunks" integer NOT NULL CHECK ("Chunks" BETWEEN 0 AND 2048),
            "Bytes" bigint NOT NULL CHECK ("Bytes" BETWEEN 0 AND 536870912),
            "ManifestHash" varchar(64),
            FOREIGN KEY ("ConsentId", "AppointmentId", "OfficeId", "ClientId") REFERENCES appointment_recording_consents ("Id", "AppointmentId", "OfficeId", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("RecorderMemberId", "OfficeId") REFERENCES team_members ("Id", "OfficeId") ON DELETE RESTRICT,
            CHECK (("SealedAt" IS NULL AND "UploadUntil" IS NULL) OR ("SealedAt" IS NOT NULL AND "UploadUntil" IS NOT NULL AND "UploadUntil" <= "EndsAt" + interval '20 seconds' AND "UploadUntil" <= "SealedAt" + interval '20 seconds')),
            CHECK ("State" <> 'AwaitingValidation' OR ("CompletedAt" IS NOT NULL AND "ManifestHash" IS NOT NULL AND "Chunks" > 0 AND "SealedAt" IS NOT NULL)),
            CHECK ("State" <> 'Interrupted' OR "InterruptedAt" IS NOT NULL)
        );
        CREATE UNIQUE INDEX "IX_appointment_recording_captures_AppointmentId" ON appointment_recording_captures ("AppointmentId") WHERE "State" IN ('Capturing', 'Closing');
        CREATE INDEX "IX_recording_captures_office" ON appointment_recording_captures ("OfficeId");
        CREATE TABLE appointment_recording_chunks (
            "CaptureId" uuid NOT NULL REFERENCES appointment_recording_captures("Id") ON DELETE RESTRICT,
            "Sequence" integer NOT NULL CHECK ("Sequence" BETWEEN 0 AND 2047),
            "Bytes" bigint NOT NULL CHECK ("Bytes" BETWEEN 1 AND 2097152),
            "Hash" varchar(64) NOT NULL CHECK ("Hash" ~ '^[a-f0-9]{64}$'),
            PRIMARY KEY ("CaptureId", "Sequence")
        );
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE appointment_recording_chunks;
        DROP TABLE appointment_recording_captures;
        """);
}

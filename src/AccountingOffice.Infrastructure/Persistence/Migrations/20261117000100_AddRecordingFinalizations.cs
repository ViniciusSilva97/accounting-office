using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261117000100_AddRecordingFinalizations")]
public sealed class AddRecordingFinalizations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE appointment_recording_captures ADD CONSTRAINT "AK_recording_capture_scope"
            UNIQUE ("Id", "OfficeId", "ClientId", "AppointmentId");
        CREATE TABLE recording_finalizations (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "AppointmentId" uuid NOT NULL,
            "SourceBytes" bigint NOT NULL CHECK ("SourceBytes" BETWEEN 1 AND 536870912),
            "SourceChunks" integer NOT NULL CHECK ("SourceChunks" BETWEEN 1 AND 2048),
            "ManifestHash" varchar(64) NOT NULL CHECK ("ManifestHash" ~ '^[a-f0-9]{64}$'),
            "MaximumDurationMilliseconds" bigint NOT NULL CHECK ("MaximumDurationMilliseconds" BETWEEN 1 AND 1803000),
            "ValidationPolicy" varchar(64) NOT NULL,
            "CreatedAt" timestamptz NOT NULL,
            "State" varchar(30) NOT NULL CHECK ("State" IN ('Pending','Processing','Ready','Failed')),
            "Attempts" integer NOT NULL CHECK ("Attempts" BETWEEN 0 AND 3),
            "ReservedBytes" bigint NOT NULL CHECK ("ReservedBytes" = "Attempts" * "SourceBytes"),
            "NextAttemptAt" timestamptz NOT NULL,
            "StartedAt" timestamptz,
            "FinishedAt" timestamptz,
            "Failure" varchar(30) NOT NULL CHECK ("Failure" IN ('None','InvalidMedia','Storage','Timeout','Quota','AttemptsExhausted')),
            "MediaHash" varchar(64),
            "DecoderBuildHash" varchar(64),
            "DurationMilliseconds" bigint NOT NULL CHECK ("DurationMilliseconds" >= 0),
            "VideoFrames" bigint NOT NULL CHECK ("VideoFrames" >= 0),
            "AudioFrames" bigint NOT NULL CHECK ("AudioFrames" >= 0),
            FOREIGN KEY ("Id", "OfficeId", "ClientId", "AppointmentId")
                REFERENCES appointment_recording_captures ("Id", "OfficeId", "ClientId", "AppointmentId") ON DELETE RESTRICT,
            CHECK ("State" <> 'Processing' OR ("StartedAt" IS NOT NULL AND "Attempts" > 0)),
            CHECK (("State" IN ('Ready','Failed')) = ("FinishedAt" IS NOT NULL)),
            CHECK ("State" <> 'Ready' OR ("MediaHash" ~ '^[a-f0-9]{64}$' AND "MediaHash" IS NOT NULL
                AND "DecoderBuildHash" ~ '^[a-f0-9]{64}$' AND "DecoderBuildHash" IS NOT NULL
                AND "DurationMilliseconds" BETWEEN 1 AND "MaximumDurationMilliseconds" AND "VideoFrames" > 0 AND "AudioFrames" > 0 AND "Failure" = 'None'))
        );
        CREATE INDEX "IX_recording_finalizations_State_NextAttemptAt" ON recording_finalizations ("State", "NextAttemptAt");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE recording_finalizations;
        ALTER TABLE appointment_recording_captures DROP CONSTRAINT "AK_recording_capture_scope";
        """);
}

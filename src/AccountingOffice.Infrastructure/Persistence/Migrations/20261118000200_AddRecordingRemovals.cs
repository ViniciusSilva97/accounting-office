using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261118000200_AddRecordingRemovals")]
public sealed class AddRecordingRemovals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE recording_removals (
            "Id" uuid PRIMARY KEY,
            "OfficeId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "AppointmentId" uuid NOT NULL,
            "RequestedByMemberId" uuid NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "Reason" varchar(30) NOT NULL CHECK ("Reason" IN ('Administrator','RetentionExpired')),
            "RetentionDays" integer NOT NULL,
            "UploadBytes" bigint NOT NULL CHECK ("UploadBytes" >= 0),
            "ProcessingBytes" bigint NOT NULL CHECK ("ProcessingBytes" >= 0),
            "RequestedAt" timestamptz NOT NULL,
            "NextAttemptAt" timestamptz NOT NULL,
            "Attempts" integer NOT NULL CHECK ("Attempts" BETWEEN 0 AND 1000000),
            "Failure" varchar(30) NOT NULL CHECK ("Failure" IN ('None','InUse','Storage')),
            "RemovedAt" timestamptz NULL,
            FOREIGN KEY ("Id", "OfficeId", "ClientId", "AppointmentId")
                REFERENCES appointment_recording_captures("Id", "OfficeId", "ClientId", "AppointmentId") ON DELETE RESTRICT,
            CHECK (("Reason" = 'Administrator' AND "RequestedByMemberId" IS NOT NULL AND "RetentionDays" = 0)
                OR ("Reason" = 'RetentionExpired' AND "RequestedByMemberId" IS NULL AND "RetentionDays" BETWEEN 1 AND 3650)),
            CHECK ("RemovedAt" IS NULL OR ("RemovedAt" >= "RequestedAt" AND "Failure" = 'None'))
        );
        CREATE INDEX "IX_recording_removals_RemovedAt_NextAttemptAt" ON recording_removals("RemovedAt", "NextAttemptAt");
        CREATE INDEX "IX_recording_removals_RequestedByMemberId" ON recording_removals("RequestedByMemberId");
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM recording_removals) THEN
                RAISE EXCEPTION 'Preserve a auditoria de remoção; desative a limpeza em vez de reverter esta migration.';
            END IF;
        END $$;
        DROP TABLE recording_removals;
        """);
}

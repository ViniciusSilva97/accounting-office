using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261118000100_AddRecordingAccess")]
public sealed class AddRecordingAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE recording_finalizations ADD CONSTRAINT "AK_recording_finalizations_Id_ClientId" UNIQUE ("Id", "ClientId");
        ALTER TABLE client_contacts ADD CONSTRAINT "AK_client_contacts_Id_ClientId" UNIQUE ("Id", "ClientId");
        CREATE TABLE recording_access_grants (
            "Id" uuid PRIMARY KEY,
            "RecordingId" uuid NOT NULL,
            "ClientId" uuid NOT NULL,
            "ContactId" uuid NOT NULL,
            "GrantedByMemberId" uuid NOT NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "CanWatch" boolean NOT NULL,
            "CanDownload" boolean NOT NULL,
            "GrantedAt" timestamptz NOT NULL,
            "RevokedAt" timestamptz NULL,
            "RevokedByMemberId" uuid NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            CHECK ("CanWatch" OR "CanDownload"),
            FOREIGN KEY ("RecordingId", "ClientId") REFERENCES recording_finalizations("Id", "ClientId") ON DELETE RESTRICT,
            FOREIGN KEY ("ContactId", "ClientId") REFERENCES client_contacts("Id", "ClientId") ON DELETE RESTRICT,
            CHECK (("RevokedAt" IS NULL) = ("RevokedByMemberId" IS NULL)),
            CHECK ("RevokedAt" IS NULL OR "RevokedAt" >= "GrantedAt")
        );
        CREATE UNIQUE INDEX "IX_recording_access_grants_RecordingId_ContactId" ON recording_access_grants("RecordingId", "ContactId") WHERE "RevokedAt" IS NULL;
        CREATE INDEX "IX_recording_access_grants_ContactId" ON recording_access_grants("ContactId");
        CREATE INDEX "IX_recording_access_grants_GrantedByMemberId" ON recording_access_grants("GrantedByMemberId");
        CREATE INDEX "IX_recording_access_grants_RevokedByMemberId" ON recording_access_grants("RevokedByMemberId");
        CREATE TABLE recording_access_activities (
            "Id" uuid PRIMARY KEY,
            "RecordingId" uuid NOT NULL REFERENCES appointment_recording_captures("Id") ON DELETE RESTRICT,
            "MemberId" uuid NULL REFERENCES team_members("Id") ON DELETE RESTRICT,
            "ContactId" uuid NULL REFERENCES client_contacts("Id") ON DELETE RESTRICT,
            "Type" varchar(30) NOT NULL CHECK ("Type" IN ('Granted','Revoked','PlaybackRequested','DownloadRequested')),
            "OccurredAt" timestamptz NOT NULL,
            "GrantId" uuid NULL REFERENCES recording_access_grants("Id") ON DELETE RESTRICT,
            CHECK (("MemberId" IS NULL) <> ("ContactId" IS NULL)),
            CHECK ("Type" NOT IN ('Granted','Revoked') OR ("MemberId" IS NOT NULL AND "GrantId" IS NOT NULL))
        );
        CREATE INDEX "IX_recording_access_activities_RecordingId_OccurredAt" ON recording_access_activities("RecordingId", "OccurredAt");
        CREATE INDEX "IX_recording_access_activities_MemberId" ON recording_access_activities("MemberId");
        CREATE INDEX "IX_recording_access_activities_ContactId" ON recording_access_activities("ContactId");
        CREATE INDEX "IX_recording_access_activities_GrantId" ON recording_access_activities("GrantId");
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE recording_access_activities;
        DROP TABLE recording_access_grants;
        ALTER TABLE client_contacts DROP CONSTRAINT "AK_client_contacts_Id_ClientId";
        ALTER TABLE recording_finalizations DROP CONSTRAINT "AK_recording_finalizations_Id_ClientId";
        """);
}

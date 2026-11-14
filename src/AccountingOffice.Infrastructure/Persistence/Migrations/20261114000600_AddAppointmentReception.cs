using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("20261114000600_AddAppointmentReception")]
public sealed class AddAppointmentReception : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE appointments
            ADD COLUMN "ArrivedAt" timestamptz,
            ADD COLUMN "AdmittedAt" timestamptz,
            ADD COLUMN "AdmittedById" uuid REFERENCES team_members("Id") ON DELETE RESTRICT,
            ADD COLUMN "FinishedAt" timestamptz,
            ADD COLUMN "FinishedById" uuid REFERENCES team_members("Id") ON DELETE RESTRICT,
            ADD CONSTRAINT "CK_appointments_arrival" CHECK ("ArrivedAt" IS NULL OR
                ("Status" <> 'Pending' AND "ArrivedAt" >= "StartsAt" - interval '10 minutes' AND "ArrivedAt" < "EndsAt")),
            ADD CONSTRAINT "CK_appointments_admission" CHECK (
                ("AdmittedAt" IS NULL AND "AdmittedById" IS NULL)
                OR ("AdmittedAt" IS NOT NULL AND "AdmittedById" IS NOT NULL AND "ArrivedAt" IS NOT NULL
                    AND "AssigneeId" IS NOT NULL AND "AdmittedById" = "AssigneeId" AND "Status" = 'Confirmed'
                    AND "AdmittedAt" >= "StartsAt" AND "AdmittedAt" >= "ArrivedAt" AND "AdmittedAt" < "EndsAt")),
            ADD CONSTRAINT "CK_appointments_finish" CHECK (
                ("FinishedAt" IS NULL AND "FinishedById" IS NULL)
                OR ("FinishedAt" IS NOT NULL AND "FinishedById" IS NOT NULL AND "AdmittedAt" IS NOT NULL
                    AND "AssigneeId" IS NOT NULL AND "FinishedById" = "AssigneeId"
                    AND "FinishedAt" >= "AdmittedAt" AND "Status" = 'Confirmed'));
        CREATE INDEX "IX_appointments_AdmittedById" ON appointments ("AdmittedById");
        CREATE INDEX "IX_appointments_FinishedById" ON appointments ("FinishedById");
        ALTER TABLE appointment_activities DROP CONSTRAINT "appointment_activities_Type_check";
        ALTER TABLE appointment_activities DROP CONSTRAINT "CK_appointment_activities_type_actor";
        ALTER TABLE appointment_activities ADD CONSTRAINT "CK_appointment_activities_type"
            CHECK ("Type" IN ('Requested', 'Confirmed', 'Cancelled', 'Arrived', 'Admitted', 'Finished'));
        ALTER TABLE appointment_activities ADD CONSTRAINT "CK_appointment_activities_type_actor"
            CHECK (("Type" NOT IN ('Requested', 'Arrived') OR "ContactId" IS NOT NULL)
                AND ("Type" NOT IN ('Confirmed', 'Admitted', 'Finished') OR "MemberId" IS NOT NULL));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM appointment_activities WHERE "Type" IN ('Arrived', 'Admitted', 'Finished');
        ALTER TABLE appointment_activities DROP CONSTRAINT "CK_appointment_activities_type_actor";
        ALTER TABLE appointment_activities DROP CONSTRAINT "CK_appointment_activities_type";
        ALTER TABLE appointment_activities ADD CONSTRAINT "appointment_activities_Type_check"
            CHECK ("Type" IN ('Requested', 'Confirmed', 'Cancelled'));
        ALTER TABLE appointment_activities ADD CONSTRAINT "CK_appointment_activities_type_actor"
            CHECK (("Type" <> 'Requested' OR "ContactId" IS NOT NULL) AND ("Type" <> 'Confirmed' OR "MemberId" IS NOT NULL));
        ALTER TABLE appointments DROP CONSTRAINT "CK_appointments_arrival";
        ALTER TABLE appointments DROP CONSTRAINT "CK_appointments_admission";
        ALTER TABLE appointments DROP CONSTRAINT "CK_appointments_finish";
        ALTER TABLE appointments DROP COLUMN "ArrivedAt", DROP COLUMN "AdmittedAt", DROP COLUMN "AdmittedById",
            DROP COLUMN "FinishedAt", DROP COLUMN "FinishedById";
        """);
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AccountingOffice.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AccountingOfficeDbContext))]
[Migration("202610150001_InitialDotNet")]
public sealed class InitialDotNet : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "offices",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                LegalName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                TradeName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                TaxId = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Timezone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_offices", item => item.Id));

        migrationBuilder.CreateTable(
            name: "team_members",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                FullName = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_team_members", item => item.Id);
                table.ForeignKey(
                    name: "FK_team_members_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "clients",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                EntityType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                TaxId = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                LegalName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                TradeName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                ServiceScope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                StartOfService = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_clients", item => item.Id);
                table.ForeignKey(
                    name: "FK_clients_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "client_assignments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                AccessLevel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                AssignedBy = table.Column<Guid>(type: "uuid", nullable: false),
                AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_client_assignments", item => item.Id);
                table.ForeignKey(
                    name: "FK_client_assignments_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_client_assignments_team_members_AssignedBy",
                    column: item => item.AssignedBy,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_client_assignments_team_members_UserId",
                    column: item => item.UserId,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "onboarding_tasks",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                Code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                Title = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                Description = table.Column<string>(type: "text", nullable: false),
                IsRequired = table.Column<bool>(type: "boolean", nullable: false),
                Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                AssignedTo = table.Column<Guid>(type: "uuid", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_onboarding_tasks", item => item.Id);
                table.ForeignKey(
                    name: "FK_onboarding_tasks_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_onboarding_tasks_team_members_AssignedTo",
                    column: item => item.AssignedTo,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "audit_events",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OfficeId = table.Column<Guid>(type: "uuid", nullable: false),
                ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                ClientId = table.Column<Guid>(type: "uuid", nullable: true),
                Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                ObjectType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                ObjectId = table.Column<Guid>(type: "uuid", nullable: false),
                MetadataJson = table.Column<string>(type: "jsonb", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_audit_events", item => item.Id);
                table.ForeignKey(
                    name: "FK_audit_events_clients_ClientId",
                    column: item => item.ClientId,
                    principalTable: "clients",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_audit_events_offices_OfficeId",
                    column: item => item.OfficeId,
                    principalTable: "offices",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_audit_events_team_members_ActorId",
                    column: item => item.ActorId,
                    principalTable: "team_members",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_offices_TaxId",
            table: "offices",
            column: "TaxId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_team_members_Email",
            table: "team_members",
            column: "Email",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_team_members_OfficeId",
            table: "team_members",
            column: "OfficeId");
        migrationBuilder.CreateIndex(
            name: "IX_clients_OfficeId_EntityType_TaxId",
            table: "clients",
            columns: ["OfficeId", "EntityType", "TaxId"],
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_client_assignments_AssignedBy",
            table: "client_assignments",
            column: "AssignedBy");
        migrationBuilder.CreateIndex(
            name: "IX_client_assignments_UserId",
            table: "client_assignments",
            column: "UserId");
        migrationBuilder.CreateIndex(
            name: "IX_client_assignments_ClientId_UserId",
            table: "client_assignments",
            columns: ["ClientId", "UserId"],
            unique: true,
            filter: "\"RevokedAt\" IS NULL");
        migrationBuilder.CreateIndex(
            name: "IX_onboarding_tasks_AssignedTo",
            table: "onboarding_tasks",
            column: "AssignedTo");
        migrationBuilder.CreateIndex(
            name: "IX_onboarding_tasks_ClientId_Code",
            table: "onboarding_tasks",
            columns: ["ClientId", "Code"],
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_audit_events_ActorId",
            table: "audit_events",
            column: "ActorId");
        migrationBuilder.CreateIndex(
            name: "IX_audit_events_ClientId",
            table: "audit_events",
            column: "ClientId");
        migrationBuilder.CreateIndex(
            name: "IX_audit_events_OfficeId_Action_OccurredAt",
            table: "audit_events",
            columns: ["OfficeId", "Action", "OccurredAt"]);
        migrationBuilder.CreateIndex(
            name: "IX_audit_events_OfficeId_ClientId_OccurredAt",
            table: "audit_events",
            columns: ["OfficeId", "ClientId", "OccurredAt"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "audit_events");
        migrationBuilder.DropTable(name: "client_assignments");
        migrationBuilder.DropTable(name: "onboarding_tasks");
        migrationBuilder.DropTable(name: "clients");
        migrationBuilder.DropTable(name: "team_members");
        migrationBuilder.DropTable(name: "offices");
    }
}


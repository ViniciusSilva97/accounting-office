using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Evidence_migration_preserves_original_versions_and_routine_on_reversal_and_reapplication()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await TestDatabase.ResetAsync(factory.Services);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var now = DateTimeOffset.UtcNow;
        var office = new Office("Escritório fictício", null, "11.111.111/0001-11", "migration@example.com", now);
        var actor = new TeamMember(office.Id, "evidence@example.com", "Autor fictício", TeamRole.Admin, now);
        var client = Client.Register(actor, actor, new ClientRegistrationData(EntityType.Company,
            "22.222.222/0001-22", "Cliente fictício", null, ServiceScope.Mixed, null, null,
            new DateOnly(2026, 11, 1)), new DateOnly(2026, 11, 1), now);
        var routine = new FiscalRoutine(office.Id, client.Id, new DateOnly(2026, 11, 1));
        var document = ClientDocument.Create(office.Id, client.Id, ClientDocumentActorKind.OfficeMember, actor.Id,
            "Fiscal fictício", ClientDocumentCategory.Fiscal, routine.Period, EvidenceFile(), now);
        var version = document.Versions.Single();
        db.Offices.Add(office);
        db.TeamMembers.Add(actor);
        db.Clients.Add(client);
        db.ClientDocuments.Add(document);
        db.Set<FiscalRoutine>().Add(routine);
        db.Set<FiscalRoutineEvidence>().Add(FiscalRoutineEvidence.Record(Guid.NewGuid(), routine, document, version, actor.Id, now));
        await db.SaveChangesAsync();
        var migrator = db.GetService<IMigrator>();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        try
        {
            await migrator.MigrateAsync("AddFiscalUnassignedAlerts");
            Assert.Equal(1, await db.Database.SqlQuery<int>(
                $"""SELECT count(*)::int AS "Value" FROM client_document_versions WHERE "Id" = {version.Id}""").SingleAsync());
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            Assert.Empty(await db.Set<FiscalRoutineEvidence>().AsNoTracking().ToArrayAsync());
            var original = await db.Set<ClientDocumentVersion>().AsNoTracking().SingleAsync(row => row.Id == version.Id);
            Assert.Equal(version.Sha256, original.Sha256);
            Assert.Equal(version.StorageKey, original.StorageKey);
            Assert.Equal(routine.Id, (await db.Set<FiscalRoutine>().AsNoTracking().SingleAsync()).Id);
            Assert.Equal(document.Id, original.DocumentId);
        }
        finally { await migrator.MigrateAsync(); }
    }
}


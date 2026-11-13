using AccountingOffice.Domain.Offices;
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
    public async Task Historical_migrations_can_be_reversed_and_reapplied_by_name_and_full_identifier()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await ResetDatabaseAsync(factory.Services);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var generator = db.GetService<IMigrationsIdGenerator>();
        Assert.IsType<CompatibleMigrationsIdGenerator>(generator);
        var assembly = db.GetService<IMigrationsAssembly>();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.NotEmpty(applied);
        foreach (var id in applied)
        {
            Assert.True(generator.IsValidId(id));
            Assert.Equal(id, assembly.FindMigrationId(id));
            Assert.Equal(id, assembly.FindMigrationId(generator.GetName(id)));
            Assert.Equal(id, assembly.FindMigrationId(generator.GetName(id).ToLowerInvariant()));
        }
        var office = new Office("Escritório fictício para migração", null,
            "11.111.111/0001-11", "migration@example.com", DateTimeOffset.UtcNow);
        db.Offices.Add(office);
        await db.SaveChangesAsync();
        var migrator = db.GetService<IMigrator>();
        try
        {
            const string predecessor = "202611080001_AddFiscalChecklistTitles";
            const string latest = "202611100001_AddOfficeAssistantSetting";
            await migrator.MigrateAsync("AddFiscalChecklistTitles");
            Assert.Equal(predecessor, (await db.Database.GetAppliedMigrationsAsync()).Last());
            Assert.Equal(new[] { latest }, (await db.Database.GetPendingMigrationsAsync()).ToArray());
            var preservedName = await db.Database.SqlQuery<string>(
                $"""SELECT "LegalName" AS "Value" FROM offices WHERE "Id" = {office.Id}""").SingleAsync();
            Assert.Equal(office.LegalName, preservedName);
            await migrator.MigrateAsync(latest);
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());

            await migrator.MigrateAsync(predecessor.ToLowerInvariant());
            Assert.Equal(predecessor, (await db.Database.GetAppliedMigrationsAsync()).Last());
            await migrator.MigrateAsync("addofficeassistantsetting");
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
            var restored = await db.Offices.AsNoTracking().SingleAsync(item => item.Id == office.Id);
            Assert.Equal(office.LegalName, restored.LegalName);
            Assert.Equal(office.TaxId, restored.TaxId);
            Assert.False(restored.AssistantEnabled);
            await migrator.MigrateAsync();
            Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        }
        finally
        {
            await migrator.MigrateAsync();
            db.Offices.Remove(office);
            await db.SaveChangesAsync();
        }
    }
}

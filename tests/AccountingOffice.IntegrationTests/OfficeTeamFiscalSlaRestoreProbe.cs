using System.Globalization;
using System.Net;
using System.Text.Json;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private sealed record FiscalSlaRestoreProbe(Guid ClientId, Guid ActorId, DateOnly[] Periods,
        string[] Rows, string[] Audit, Guid[] AuditIds);

    private static async Task<FiscalSlaRestoreProbe> SeedFiscalSlaRestoreAsync(OfficeScenario s)
    {
        DateOnly[] periods = [new(2027,1,1), new(2027,2,1), new(2027,3,1), new(2027,4,1)];
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var routines = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>();
            for (var i = 0; i < periods.Length; i++)
            {
                var period = periods[i]; await routines.StartAsync(s.AdminId, s.ClientId, period, default);
                var state = await service.ReadSlaAsync(s.AdminId, s.ClientId, period, default);
                var instant = s.Factory.Clock.UtcNow.AddHours(i == 2 ? -24 : 24);
                var local = TimeZoneInfo.ConvertTime(instant, state.TimeZone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
                await service.PlanSlaAsync(s.AdminId, s.ClientId, period, 0, local, state.CurrentTimezoneId, "Compromisso de restauração", default);
                if (i == 0)
                {
                    local = TimeZoneInfo.ConvertTime(instant.AddHours(1), state.TimeZone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
                    await service.PlanSlaAsync(s.AdminId, s.ClientId, period, 1, local, state.CurrentTimezoneId, "Prazo revisto antes da cópia", default);
                }
                else if (i == 3)
                    await service.CancelSlaAsync(s.AdminId, s.ClientId, period, 1, "Dispensa preservada na cópia", default);
                else
                    for (var step = 0; step < 3; step++)
                        await routines.CompleteAsync(s.AdminId, s.ClientId, period, (FiscalRoutineStep)step, default);
            }
        }
        // Read canonical persisted values after all writes, including PostgreSQL timestamp precision.
        await using var read = s.Factory.Services.CreateAsyncScope(); var db = read.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var rows = await db.Set<FiscalRoutineSla>().AsNoTracking().Where(x => x.ClientId == s.ClientId).OrderBy(x => x.Id).ToArrayAsync();
        var audit = await db.AuditEvents.AsNoTracking().Where(x => x.ClientId == s.ClientId && x.ObjectType == nameof(FiscalRoutineSla))
            .OrderBy(x => x.Id).ToArrayAsync();
        Assert.Equal(4, rows.Length); Assert.Equal(8, audit.Length);
        return new(s.ClientId, s.AdminId, periods, rows.Select(x => JsonSerializer.Serialize(x)).ToArray(),
            audit.Select(x => JsonSerializer.Serialize(x)).ToArray(), audit.Select(x => x.Id).ToArray());
    }

    private static async Task VerifyFiscalSlaRestoreAsync(WebApplicationFactory<Program> factory,
        FiscalSlaRestoreProbe probe, HttpClient office, HttpClient portal)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var rows = await db.Set<FiscalRoutineSla>().AsNoTracking().Where(x => x.ClientId == probe.ClientId).OrderBy(x => x.Id).ToArrayAsync();
            var audit = await db.AuditEvents.AsNoTracking().Where(x => probe.AuditIds.Contains(x.Id)).OrderBy(x => x.Id).ToArrayAsync();
            Assert.Equal(probe.Rows, rows.Select(x => JsonSerializer.Serialize(x)).ToArray());
            Assert.Equal(probe.Audit, audit.Select(x => JsonSerializer.Serialize(x)).ToArray());
            var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineSlaService>();
            FiscalSlaStatus[] expected = [FiscalSlaStatus.Tracking, FiscalSlaStatus.Met, FiscalSlaStatus.Breached, FiscalSlaStatus.Cancelled];
            for (var i = 0; i < probe.Periods.Length; i++)
            {
                var state = await service.ReadSlaAsync(probe.ActorId, probe.ClientId, probe.Periods[i], default);
                Assert.Equal(expected[i], state.Status); Assert.Equal(2, state.History.Count);
                Assert.Equal(i is 0 or 3, state.CanWrite);
                var path = $"/clients/{probe.ClientId}/fiscal-sla?competencia={probe.Periods[i]:yyyy-MM}";
                Assert.Equal(HttpStatusCode.OK, (await office.GetAsync(path)).StatusCode);
                Denied(await portal.GetAsync(path));
            }
            var active = await service.ReadSlaAsync(probe.ActorId, probe.ClientId, probe.Periods[0], default);
            var newLocal = TimeZoneInfo.ConvertTime(active.Sla!.DueAt.AddHours(1), active.TimeZone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
            await service.PlanSlaAsync(probe.ActorId, probe.ClientId, probe.Periods[0], 2, newLocal, active.CurrentTimezoneId, "Retomada no banco restaurado", default);
            Assert.Equal(3, (await service.ReadSlaAsync(probe.ActorId, probe.ClientId, probe.Periods[0], default)).Sla!.Version);
            var preserved = await db.AuditEvents.AsNoTracking().Where(x => probe.AuditIds.Contains(x.Id)).OrderBy(x => x.Id).ToArrayAsync();
            Assert.Equal(probe.Audit, preserved.Select(x => JsonSerializer.Serialize(x)).ToArray());
            await Assert.ThrowsAsync<DomainConflictException>(() => service.CancelSlaAsync(probe.ActorId, probe.ClientId, probe.Periods[1], 2, "Não alterar resultado", default));
        }
        foreach (var sync in new[] { false, true })
        {
            await using var scope = factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var frozen = await db.Set<FiscalRoutineSla>().FirstAsync(x => x.ClientId == probe.ClientId && x.ReleasedAt != null);
            db.Entry(frozen).Property(x => x.DueAt).CurrentValue = frozen.DueAt.AddDays(1);
            if (sync) Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }
}

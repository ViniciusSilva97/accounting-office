using System.Net;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalPortfolio(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId)
    {
        const string path = "/clients/fiscal-routines";
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Assert.Contains("Carteira fiscal", await admin.GetStringAsync("/clients"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?competencia=2026-13")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?status=999")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?porPrazo=invalido")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?responsabilidade=999")).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var other = await db.Clients.SingleAsync(client => client.LegalName == "Outra empresa fiscal");
            var overdue = new FiscalRoutine(other.OfficeId, other.Id, new DateOnly(2026, 11, 1));
            overdue.Plan(null, new DateOnly(2000, 1, 1));
            db.Set<FiscalRoutine>().Add(overdue);
            await db.SaveChangesAsync();
        }

        var completed = WebUtility.HtmlDecode(await admin.GetStringAsync(path + "?competencia=2026-11&status=Completed"));
        Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2026-11", completed);
        Assert.Contains("3 de 3", completed);
        Assert.Contains("01/01/2000", completed);
        Assert.Contains("Colega fictício", completed);
        Assert.DoesNotContain("Outra empresa fiscal", completed);

        var overduePage = await admin.GetStringAsync(path + "?competencia=2026-11&status=Overdue");
        Assert.Contains("Outra empresa fiscal", overduePage);
        Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine", overduePage);
        var colleaguePage = await colleague.GetStringAsync(path + "?competencia=2026-11");
        Assert.Contains($"/clients/{clientId}/fiscal-routine", colleaguePage);
        Assert.DoesNotContain("Outra empresa fiscal", colleaguePage);

        var notStarted = await admin.GetStringAsync(path + "?competencia=2026-12&status=NotStarted");
        Assert.Contains("Outra empresa fiscal", notStarted);
        Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine", notStarted);
        var inProgress = await admin.GetStringAsync(path + "?competencia=2026-12&status=InProgress");
        Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2026-12", inProgress);
        Assert.Contains("0 de 3", inProgress);
        Assert.DoesNotContain("Outra empresa fiscal", inProgress);

        const string agenda = path + "?porPrazo=true&competencia=2000-01";
        const string nov = "?competencia=2026-11";
        const string dec = "?competencia=2026-12";
        const string oct = "?competencia=2026-10";
        var routinePath = $"/clients/{clientId}/fiscal-routine";
        var beforePlanning = WebUtility.HtmlDecode(await admin.GetStringAsync(agenda));
        Assert.Contains(routinePath + nov, beforePlanning);
        Assert.DoesNotContain(routinePath + dec, beforePlanning);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var december = await db.Set<FiscalRoutine>().SingleAsync(routine =>
                routine.ClientId == clientId && routine.Period == new DateOnly(2026, 12, 1));
            december.Plan(null, new DateOnly(2000, 1, 31));
            var october = new FiscalRoutine(december.OfficeId, clientId, new DateOnly(2026, 10, 1));
            october.Plan(null, new DateOnly(2000, 2, 1));
            db.Set<FiscalRoutine>().Add(october);
            await db.SaveChangesAsync();
        }

        var january = WebUtility.HtmlDecode(await admin.GetStringAsync(agenda));
        Assert.Contains("Agenda de prazos fiscais", january);
        Assert.Contains("Outra empresa fiscal", january);
        Assert.Contains("31/01/2000", january);
        Assert.Contains(routinePath + nov, january);
        Assert.Contains(routinePath + dec, january);
        Assert.DoesNotContain(routinePath + oct, january);
        Assert.True(january.IndexOf(routinePath + nov, StringComparison.Ordinal)
            < january.IndexOf(routinePath + dec, StringComparison.Ordinal));

        var colleagueAgenda = WebUtility.HtmlDecode(await colleague.GetStringAsync(agenda + "&status=Overdue"));
        Assert.Contains(routinePath + dec, colleagueAgenda);
        Assert.DoesNotContain(routinePath + nov, colleagueAgenda);
        Assert.DoesNotContain("Outra empresa fiscal", colleagueAgenda);
        var february = await admin.GetStringAsync(path + "?porPrazo=true&competencia=2000-02");
        Assert.Contains(routinePath + oct, february);
        Assert.DoesNotContain(routinePath + dec, february);

        var mine = await colleague.GetStringAsync(agenda + "&responsabilidade=Mine&status=Completed");
        Assert.Contains(routinePath + nov, mine);
        Assert.DoesNotContain(routinePath + dec, mine);
        Assert.DoesNotContain("Outra empresa fiscal", mine);
        Assert.Contains("responsabilidade=Mine", mine);
        Assert.Matches(@"<span>Concluída</span>\s*<strong>1</strong>", WebUtility.HtmlDecode(mine));
        var adminMine = await admin.GetStringAsync(agenda + "&responsabilidade=Mine");
        Assert.DoesNotContain(routinePath + nov, adminMine);
        Assert.DoesNotContain(routinePath + dec, adminMine);
        Assert.Matches(@"<span>Concluída</span>\s*<strong>0</strong>", WebUtility.HtmlDecode(adminMine));
        var unassigned = await colleague.GetStringAsync(agenda + "&responsabilidade=Unassigned");
        Assert.Contains(routinePath + dec, unassigned);
        Assert.DoesNotContain(routinePath + nov, unassigned);
        Assert.DoesNotContain("Outra empresa fiscal", unassigned);

        var assignedMonth = await colleague.GetStringAsync(path + "?competencia=2026-11&responsabilidade=Mine");
        Assert.Contains(routinePath + nov, assignedMonth);
        var unassignedMonth = await admin.GetStringAsync(path + "?competencia=2026-11&responsabilidade=Unassigned");
        Assert.Contains("Outra empresa fiscal", unassignedMonth);
        Assert.DoesNotContain(routinePath + nov, unassignedMonth);
        var notStartedMonth = await admin.GetStringAsync(path + "?competencia=2026-12&responsabilidade=Unassigned");
        Assert.Contains("Outra empresa fiscal", notStartedMonth);
    }
}

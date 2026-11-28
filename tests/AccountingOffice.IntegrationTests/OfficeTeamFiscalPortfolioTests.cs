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
        Assert.Contains("Visões da Carteira Fiscal", completed);
        Assert.Contains("Rotinas por empresa", completed);

        var origin = path + "?competencia=2026-12&responsabilidade=All&status=InProgress";
        var routineWithOrigin = $"/clients/{clientId}/fiscal-routine?competencia=2026-12&carteira={Uri.EscapeDataString(origin)}";
        var filtered = WebUtility.HtmlDecode(await admin.GetStringAsync(origin));
        Assert.Contains(routineWithOrigin, filtered);
        var routinePage = WebUtility.HtmlDecode(await admin.GetStringAsync(routineWithOrigin));
        Assert.Contains($"href=\"{origin}\"", routinePage);
        Assert.Contains("Voltar à Carteira Fiscal", routinePage);
        using var response = await admin.PostAsync(routineWithOrigin + "&handler=OpenPending",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(routinePage),
                ["itemId"] = Guid.NewGuid().ToString(),
                ["title"] = "Conferir contexto da Carteira Fiscal",
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains($"carteira={Uri.EscapeDataString(origin)}", response.Headers.Location!.OriginalString);
        var outsideOrigin = await admin.GetStringAsync($"/clients/{clientId}/fiscal-routine?competencia=2026-12&carteira=https%3A%2F%2Fexample.com");
        Assert.DoesNotContain("Voltar à Carteira Fiscal", outsideOrigin);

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

        await VerifyUpcomingFiscalDeadlines(factory, admin, colleague, clientId);
    }

    private static async Task VerifyUpcomingFiscalDeadlines(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId)
    {
        await SeedUpcomingFiscalData(factory, clientId);
        const string path = "/clients/fiscal-routines?proximos=true";
        var routinePath = $"/clients/{clientId}/fiscal-routine?competencia=2025-";
        // Já é dezembro em UTC, mas ainda é novembro no escritório.
        factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
        try
        {
            var week = WebUtility.HtmlDecode(await admin.GetStringAsync(path));
            Assert.Contains("Próximos 7 dias", week);
            Assert.Contains(routinePath + "01", week);
            Assert.Contains(routinePath + "02", week);
            Assert.Contains("Outra empresa fiscal", week);
            Assert.True(week.IndexOf(routinePath + "01", StringComparison.Ordinal)
                < week.IndexOf(routinePath + "02", StringComparison.Ordinal));
            foreach (var month in new[] { "03", "04", "05", "06" })
                Assert.DoesNotContain(routinePath + month, week);

            var assigned = await colleague.GetStringAsync(path + "&responsabilidade=Mine");
            Assert.Contains(routinePath + "01", assigned);
            Assert.DoesNotContain(routinePath + "02", assigned);
            var accessible = await colleague.GetStringAsync(path);
            Assert.Contains(routinePath + "02", accessible);
            Assert.DoesNotContain("Outra empresa fiscal", accessible);

            const string overdue = "/clients/fiscal-routines?atrasados=true";
            var late = await colleague.GetStringAsync(overdue);
            Assert.Contains("Prazos em atraso", late);
            Assert.Contains(routinePath + "08", late);
            Assert.Contains(routinePath + "04", late);
            Assert.True(late.IndexOf(routinePath + "08", StringComparison.Ordinal)
                < late.IndexOf(routinePath + "04", StringComparison.Ordinal));
            foreach (var month in new[] { "01", "02", "03", "05", "06", "07" })
                Assert.DoesNotContain(routinePath + month, late);
            Assert.DoesNotContain("Outra empresa fiscal", late);
            Assert.Contains("Outra empresa fiscal", await admin.GetStringAsync(overdue));
            var unassignedLate = await colleague.GetStringAsync(overdue + "&responsabilidade=Unassigned");
            Assert.Contains(routinePath + "04", unassignedLate);
            Assert.DoesNotContain(routinePath + "08", unassignedLate);

            const string todayPath = "/clients/fiscal-routines?hoje=true";
            var dueToday = await colleague.GetStringAsync(todayPath + "&responsabilidade=Mine");
            Assert.Contains("Vencem hoje", dueToday);
            Assert.Contains(routinePath + "01", dueToday);
            foreach (var month in new[] { "02", "04", "08", "09" })
                Assert.DoesNotContain(routinePath + month, dueToday);
            Assert.DoesNotContain("Outra empresa fiscal", dueToday);
            Assert.Contains("Outra empresa fiscal", await admin.GetStringAsync(todayPath));
            Assert.Equal(HttpStatusCode.BadRequest,
                (await admin.GetAsync(todayPath + "&atrasados=true")).StatusCode);
        }
        finally
        {
            factory.Clock.FixedNow = null;
        }
    }

    private static async Task SeedUpcomingFiscalData(AccountingOfficeApiFactory factory, Guid clientId)
    {
        var today = new DateOnly(2026, 11, 30);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(row => row.Id == clientId);
            var other = await db.Clients.SingleAsync(row => row.LegalName == "Outra empresa fiscal");
            var member = await db.TeamMembers.SingleAsync(row => row.Email == "colega@example.com");
            FiscalRoutine AddRoutine(Guid owner, int month, DateOnly? due, Guid? assignee = null)
            {
                var routine = new FiscalRoutine(client.OfficeId, owner, new DateOnly(2025, month, 1));
                routine.Plan(assignee, due);
                db.Set<FiscalRoutine>().Add(routine);
                return routine;
            }

            AddRoutine(clientId, 1, today, member.Id);
            AddRoutine(clientId, 2, today.AddDays(6));
            AddRoutine(clientId, 3, today.AddDays(7));
            AddRoutine(clientId, 4, today.AddDays(-1));
            var completed = AddRoutine(clientId, 5, today.AddDays(1));
            foreach (var step in Enum.GetValues<FiscalRoutineStep>())
                completed.Complete(step, hasOpenPendingItems: false);
            AddRoutine(clientId, 6, null);
            var completedLate = AddRoutine(clientId, 7, today.AddDays(-2));
            foreach (var step in Enum.GetValues<FiscalRoutineStep>())
                completedLate.Complete(step, hasOpenPendingItems: false);
            AddRoutine(clientId, 8, today.AddDays(-5), member.Id);
            var completedToday = AddRoutine(clientId, 9, today);
            foreach (var step in Enum.GetValues<FiscalRoutineStep>())
                completedToday.Complete(step, hasOpenPendingItems: false);
            AddRoutine(other.Id, 1, today.AddDays(1));
            AddRoutine(other.Id, 2, today);
            await db.SaveChangesAsync();
        }

    }

}

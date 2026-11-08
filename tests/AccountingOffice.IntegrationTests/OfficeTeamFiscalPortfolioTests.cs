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
    }
}

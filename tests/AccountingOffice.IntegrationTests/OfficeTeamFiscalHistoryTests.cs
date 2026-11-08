using System.Net;
using System.Text.RegularExpressions;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalHistory(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId)
    {
        var routine = $"/clients/{clientId}/fiscal-routine";
        var history = routine + "/history";
        const string november = "?competencia=2026-11";
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(history + november)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(history + "?competencia=2026-13")).StatusCode);
        Assert.Contains(history + november, await colleague.GetStringAsync(routine + november));

        var page = WebUtility.HtmlDecode(await colleague.GetStringAsync(history + november));
        Assert.Contains("Rotina iniciada", page);
        Assert.Contains("Planejamento atualizado", page);
        Assert.Contains("Colega fictício · 01/01/2000", page);
        Assert.Equal(3, Regex.Matches(page, "<td>Etapa concluída</td>").Count);
        Assert.Contains("Conferir documentos recebidos", page);
        Assert.Contains("Resolver pendências e divergências", page);
        Assert.Contains("Liberar para apuração externa", page);
        Assert.DoesNotContain("fiscal_routine.planned", page);
        Assert.DoesNotContain("assigneeId", page);

        var december = WebUtility.HtmlDecode(await admin.GetStringAsync(history + "?competencia=2026-12"));
        Assert.Contains("Rotina iniciada", december);
        Assert.DoesNotContain("Etapa concluída", december);
        Assert.DoesNotContain("Planejamento atualizado", december);
        Assert.Contains("Nenhum registro fiscal", await admin.GetStringAsync(history + "?competencia=2027-01"));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var otherId = await db.Clients.Where(client => client.LegalName == "Outra empresa fiscal")
            .Select(client => client.Id).SingleAsync();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await colleague.GetAsync($"/clients/{otherId}/fiscal-routine/history" + november)).StatusCode);
    }
}

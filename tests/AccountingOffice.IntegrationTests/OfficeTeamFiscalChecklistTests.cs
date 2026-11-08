using System.Net;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalChecklist(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId, Guid adminId)
    {
        const string settings = "/clients/fiscal-routines/settings";
        var path = $"/clients/{clientId}/fiscal-routine";
        var initial = await admin.GetStringAsync(settings);
        var token = ExtractAntiforgeryToken(initial);
        Assert.Contains(FiscalChecklist.DefaultReviewTitle, initial);
        Assert.Contains("Editar modelo fiscal", await admin.GetStringAsync("/clients/fiscal-routines"));
        Assert.DoesNotContain("Editar modelo fiscal", await colleague.GetStringAsync("/clients/fiscal-routines"));
        Assert.Equal(HttpStatusCode.Redirect, (await colleague.GetAsync(settings)).StatusCode);

        Task<HttpResponseMessage> Save(string reviewTitle) =>
            admin.PostAsync(settings, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Input.ReviewTitle"] = reviewTitle,
                ["Input.PendingTitle"] = "Tratar inconsistências",
                ["Input.ReleaseTitle"] = "Liberar lote fiscal",
            }));

        Assert.Equal(HttpStatusCode.OK, (await Save(new string('x', 121))).StatusCode);
        Assert.Contains(FiscalChecklist.DefaultReviewTitle, await admin.GetStringAsync(settings));

        var routineToken = ExtractAntiforgeryToken(await admin.GetStringAsync(path + "?competencia=2027-03"));
        Assert.Equal(HttpStatusCode.Redirect, (await Save("  Revisar notas do mês  ")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Save("Revisar notas do mês")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalRoutine(admin, path, "Start", routineToken, "2027-03")).StatusCode);
        var march = WebUtility.HtmlDecode(await admin.GetStringAsync(path + "?competencia=2027-03"));
        Assert.Contains("Revisar notas do mês", march);
        Assert.Contains("Tratar inconsistências", march);
        Assert.Contains("Liberar lote fiscal", march);
        Assert.Contains(FiscalChecklist.DefaultReviewTitle, await admin.GetStringAsync(path + "?competencia=2026-11"));

        Assert.Equal(HttpStatusCode.Redirect, (await Save("Conferir entradas do mês")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalRoutine(admin, path, "Start", routineToken, "2027-04")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalRoutine(admin, path, "Start", routineToken, "2027-03")).StatusCode);
        var april = WebUtility.HtmlDecode(await admin.GetStringAsync(path + "?competencia=2027-04"));
        Assert.Contains("Conferir entradas do mês", april);
        Assert.Contains("Revisar notas do mês", WebUtility.HtmlDecode(await admin.GetStringAsync(path + "?competencia=2027-03")));

        Assert.Equal(HttpStatusCode.Redirect, (await PostFiscalRoutine(admin, path, "Complete", routineToken,
            "2027-03", nameof(FiscalRoutineStep.ReviewDocuments))).StatusCode);
        var history = WebUtility.HtmlDecode(await admin.GetStringAsync(path + "/history?competencia=2027-03"));
        Assert.Contains("Revisar notas do mês", history);
        Assert.DoesNotContain("Conferir entradas do mês", history);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(2, await db.AuditEvents.CountAsync(entry =>
            entry.Action == "office.fiscal_checklist_updated" && entry.ActorId == adminId));
    }
}

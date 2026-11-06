using System.Net;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalRoutine(AccountingOfficeApiFactory factory, HttpClient admin,
        HttpClient colleague, Guid clientId, Guid adminId, Guid memberId)
    {
        const string period = "2026-11";
        var path = $"/clients/{clientId}/fiscal-routine";
        var page = path + "?competencia=" + period;
        Assert.Contains("Abrir rotina fiscal", await admin.GetStringAsync($"/clients/{clientId}"));
        Assert.Contains("Nenhuma rotina iniciada", await admin.GetStringAsync(path));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?competencia=2026-13")).StatusCode);

        var adminToken = ExtractAntiforgeryToken(await admin.GetStringAsync(page));
        var colleagueToken = ExtractAntiforgeryToken(await colleague.GetStringAsync(page));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync(path + "?handler=Start",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["competencia"] = period }))).StatusCode);

        Task<HttpResponseMessage> Start(HttpClient browser, string token, string month = period) =>
            PostFiscalRoutine(browser, path, "Start", token, month);

        Task<HttpResponseMessage> Complete(HttpClient browser, string token, string? step) =>
            PostFiscalRoutine(browser, path, "Complete", token, period, step);

        Assert.All(await Task.WhenAll(Start(admin, adminToken), Start(colleague, colleagueToken)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Contains("0 de 3 etapas concluídas", await admin.GetStringAsync(page));
        Assert.Equal(HttpStatusCode.BadRequest, (await Complete(admin, adminToken, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Complete(admin, adminToken, "Inválida")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Complete(admin, adminToken, nameof(FiscalRoutineStep.ReleaseForExternalProcessing))).StatusCode);

        Assert.All(await Task.WhenAll(
            Complete(admin, adminToken, nameof(FiscalRoutineStep.ReviewDocuments)),
            Complete(colleague, colleagueToken, nameof(FiscalRoutineStep.ReviewDocuments))),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Equal(HttpStatusCode.Redirect,
            (await Complete(colleague, colleagueToken, nameof(FiscalRoutineStep.ResolvePendingItems))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect,
            (await Complete(admin, adminToken, nameof(FiscalRoutineStep.ReleaseForExternalProcessing))).StatusCode);
        Assert.Contains("3 de 3 etapas concluídas", await admin.GetStringAsync(page));

        Assert.Equal(HttpStatusCode.Redirect, (await Start(admin, adminToken, "2026-12")).StatusCode);
        Assert.Contains("0 de 3 etapas concluídas", await admin.GetStringAsync(path + "?competencia=2026-12"));
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var routine = await db.Set<FiscalRoutine>().SingleAsync(row => row.ClientId == clientId && row.Period == new DateOnly(2026, 11, 1));
        Assert.Equal(3, routine.CompletedSteps);
        var audit = await db.AuditEvents.Where(row => row.ObjectId == routine.Id).ToListAsync();
        Assert.Single(audit, row => row.Action == "fiscal_routine.started");
        Assert.Equal(3, audit.Count(row => row.Action == "fiscal_routine.step_completed"));
        Assert.Contains(audit, row => row.ActorId == memberId && row.MetadataJson.Contains(nameof(FiscalRoutineStep.ResolvePendingItems), StringComparison.Ordinal));
        Assert.Contains(audit, row => row.ActorId == adminId && row.MetadataJson.Contains(nameof(FiscalRoutineStep.ReleaseForExternalProcessing), StringComparison.Ordinal));
    }

    private static Task<HttpResponseMessage> PostFiscalRoutine(HttpClient browser, string path, string handler,
        string token, string month, string? step = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["competencia"] = month,
            ["__RequestVerificationToken"] = token,
        };
        if (step is not null)
            fields["step"] = step;

        return browser.PostAsync(path + "?handler=" + handler, new FormUrlEncodedContent(fields));
    }
}

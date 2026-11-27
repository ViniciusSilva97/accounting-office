using System.Net;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Admission_intake_creates_a_payroll_request_visible_to_the_contact_and_assigned_office()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        const string path = "/portal/requests/admission";
        using var anonymous = Browser(scenario.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Assert.Contains(path, await portal.GetStringAsync("/portal/requests"));
        var token = ExtractAntiforgeryToken(await portal.GetStringAsync(path));
        var fields = new Dictionary<string, string>
        {
            ["WorkerName"] = "Trabalhador fictício",
            ["JobTitle"] = "Assistente",
            ["StartDate"] = "2026-11-31",
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await portal.PostAsync(path, new FormUrlEncodedContent(fields))).StatusCode);
        fields["__RequestVerificationToken"] = token;
        Assert.Equal(HttpStatusCode.OK, (await portal.PostAsync(path, new FormUrlEncodedContent(fields))).StatusCode);
        fields["StartDate"] = "2026-12-01";
        var result = await portal.PostAsync(path, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        Assert.Equal("/portal/requests", result.Headers.Location?.OriginalString);

        const string title = "Admissão — Assistente";
        Assert.Contains(title, WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/requests")));
        Assert.Contains(title, WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync($"/clients/{scenario.ClientId}/requests")));
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var request = await db.ServiceRequests.Include(row => row.Activities).SingleAsync(row => row.Title == title);
        Assert.Equal(scenario.ClientId, request.ClientId);
        Assert.Equal(scenario.ContactId, request.CreatedByContactId);
        Assert.Equal(ServiceRequestType.Payroll, request.Type);
        Assert.Equal(ServiceRequestStatus.Open, request.Status);
        Assert.Equal(ServiceRequestActivityType.Opened, Assert.Single(request.Activities).Type);
        Assert.Contains("Trabalhador fictício", request.Description);
        Assert.Contains("01/12/2026", request.Description);
        Assert.True(await db.InternalNotifications.AnyAsync(row => row.ReferenceId == request.Id));
    }
}

using System.Globalization;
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
    public async Task Office_opens_fiscal_request_and_records_approval_without_a_portal_contact()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var officeId = await db.TeamMembers.Where(row => row.Id == scenario.AdminId)
            .Select(row => row.OfficeId).SingleAsync();
        var clientId = await db.Clients.Where(row => row.OfficeId == officeId && row.Id != scenario.ClientId)
            .Select(row => row.Id).SingleAsync();
        Assert.False(await db.ClientContacts.AnyAsync(contact => contact.ClientId == clientId));

        var requestsPath = $"/clients/{clientId}/requests";
        var intakePath = $"{requestsPath}/fiscal";
        var details = await scenario.Admin.GetStringAsync($"/clients/{clientId}");
        Assert.Contains($"href=\"{intakePath}\"", details);
        using var outsidePortfolio = await scenario.Colleague.GetAsync(intakePath);
        Assert.Equal(HttpStatusCode.Forbidden, outsidePortfolio.StatusCode);

        var fields = new Dictionary<string, string>
        {
            ["Title"] = "Conferir arquivos da competência",
            ["Description"] = "Cliente pediu conferência dos documentos fiscais recebidos.",
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(intakePath)),
        };
        using var missingChannel = await scenario.Admin.PostAsync(intakePath, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, missingChannel.StatusCode);
        Assert.Contains("Informe o canal de recebimento",
            WebUtility.HtmlDecode(await missingChannel.Content.ReadAsStringAsync()));
        Assert.False(await db.ServiceRequests.AnyAsync(request => request.ClientId == clientId));

        fields["Channel"] = "Phone";
        using var opened = await scenario.Admin.PostAsync(intakePath, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
        var request = await db.ServiceRequests.AsNoTracking().Include(row => row.Activities)
            .SingleAsync(row => row.ClientId == clientId);
        Assert.Equal(ServiceRequestType.Fiscal, request.Type);
        Assert.Null(request.Kind);
        Assert.Null(request.CreatedByContactId);
        Assert.Equal(scenario.AdminId, request.CreatedByOfficeMemberId);
        Assert.Equal(OfficeIntakeChannel.Phone, request.IntakeChannel);
        var openedActivity = Assert.Single(request.Activities);
        Assert.Equal(ServiceRequestActivityType.Opened, openedActivity.Type);
        Assert.Equal(ServiceRequestActorKind.OfficeMember, openedActivity.ActorKind);
        Assert.Equal(scenario.AdminId, openedActivity.ActorId);
        Assert.Equal($"{requestsPath}#request-{request.Id}", opened.Headers.Location?.OriginalString);

        var list = WebUtility.HtmlDecode(await scenario.Admin.GetStringAsync(requestsPath));
        Assert.Contains("Telefone", list);
        fields = new()
        {
            ["requestId"] = request.Id.ToString(),
            ["message"] = "Confirme os documentos que serão considerados na conferência.",
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(list),
        };
        using var pending = await scenario.Admin.PostAsync($"{requestsPath}?handler=RequestApproval",
            new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, pending.StatusCode);
        var pendingPage = WebUtility.HtmlDecode(await scenario.Admin.GetStringAsync(requestsPath));
        Assert.Contains("Decisão recebida fora do portal", pendingPage);
        var awaitingApproval = await db.ServiceRequests.AsNoTracking().SingleAsync(row => row.Id == request.Id);
        var approvalTime = Assert.IsType<DateTimeOffset>(awaitingApproval.ApprovalRequestedAt);
        fields.Remove("message");
        fields["expectedApproval"] = approvalTime.ToString("O", CultureInfo.InvariantCulture);
        fields["approved"] = "true";
        fields["confirmedBy"] = "Responsável fictício";
        fields["confirmedOn"] = approvalTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        fields["channel"] = "Email";
        fields["evidenceReference"] = "E-mail de conferência";
        var decisionPath = $"{requestsPath}?handler=RecordOfficeApprovalDecision";
        using var recorded = await scenario.Admin.PostAsync(decisionPath, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, recorded.StatusCode);
        using var repeated = await scenario.Admin.PostAsync(decisionPath, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        var decided = await db.ServiceRequests.AsNoTracking().Include(row => row.Activities)
            .SingleAsync(row => row.Id == request.Id);
        Assert.Equal(ServiceRequestApprovalStatus.Approved, decided.ApprovalStatus);
        var decision = Assert.Single(decided.Activities, item => item.Type == ServiceRequestActivityType.OfficeDecision);
        Assert.Equal(scenario.AdminId, decision.ActorId);
        Assert.Contains("Responsável fictício", decision.Message);
        Assert.Contains("E-mail de conferência", decision.Message);
        Assert.False(await db.ClientContacts.AnyAsync(contact => contact.ClientId == clientId));
    }
}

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
    public async Task Office_admission_origin_filters_keep_the_selected_origin_after_an_update()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var actor = await db.TeamMembers.SingleAsync(member => member.Id == scenario.AdminId);
        var now = DateTimeOffset.UtcNow;
        var startDate = new DateOnly(2026, 12, 15);
        var officeAdmission = ServiceRequest.OpenOfficeAdmission(actor.OfficeId, scenario.ClientId, actor,
            OfficeIntakeChannel.Email, new AdmissionIntakeData("Pessoa do escritório", "Auxiliar", startDate), now);
        var portalAdmission = ServiceRequest.Open(actor.OfficeId, scenario.ClientId, scenario.ContactId,
            new AdmissionIntakeData("Pessoa do portal", "Assistente", startDate).ToRequestData(), now);
        var generalPayroll = ServiceRequest.Open(actor.OfficeId, scenario.ClientId, scenario.ContactId,
            new OpenServiceRequestData(ServiceRequestType.Payroll, ServiceRequestPriority.Normal,
                "Solicitação avulsa", "Pedido de folha sem admissão."), now);
        db.ServiceRequests.AddRange(officeAdmission, portalAdmission, generalPayroll);
        await db.SaveChangesAsync();

        var path = $"/clients/{scenario.ClientId}/requests";
        var admissionsPath = path + "?admissoes=true";
        var officePath = admissionsPath + "&origem=escritorio";
        var portalPath = admissionsPath + "&origem=portal";
        var full = await scenario.Colleague.GetStringAsync(path);
        Assert.Contains($"href=\"{path}/admission\"", full);
        Assert.Contains($"id=\"request-{generalPayroll.Id}\"", full);
        var admissions = await scenario.Colleague.GetStringAsync(admissionsPath);
        Assert.Contains($"id=\"request-{officeAdmission.Id}\"", admissions);
        Assert.Contains($"id=\"request-{portalAdmission.Id}\"", admissions);
        Assert.DoesNotContain($"id=\"request-{generalPayroll.Id}\"", admissions);
        var portalOnly = await scenario.Colleague.GetStringAsync(portalPath);
        Assert.Contains($"id=\"request-{portalAdmission.Id}\"", portalOnly);
        Assert.DoesNotContain($"id=\"request-{officeAdmission.Id}\"", portalOnly);
        Assert.DoesNotContain($"id=\"request-{generalPayroll.Id}\"", portalOnly);

        using var filterRequest = new HttpRequestMessage(HttpMethod.Get, officePath);
        filterRequest.Headers.Add("HX-Request", "true");
        filterRequest.Headers.Add("HX-Target", "office-request-results");
        using var filtered = await scenario.Colleague.SendAsync(filterRequest);
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        var officeOnly = await filtered.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<html", officeOnly);
        Assert.Contains($"id=\"request-{officeAdmission.Id}\"", officeOnly);
        Assert.DoesNotContain($"id=\"request-{portalAdmission.Id}\"", officeOnly);
        Assert.DoesNotContain($"id=\"request-{generalPayroll.Id}\"", officeOnly);
        Assert.Contains("origem=escritorio", officeOnly);

        using var updated = await scenario.Colleague.PostAsync(officePath + "&handler=Comment",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["requestId"] = officeAdmission.Id.ToString(),
                ["message"] = "Admissão aberta pelo escritório em conferência.",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(officeOnly),
            }));
        Assert.Equal(HttpStatusCode.Redirect, updated.StatusCode);
        Assert.Equal($"{officePath}#request-{officeAdmission.Id}", updated.Headers.Location?.OriginalString);
        var reloaded = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(officePath));
        Assert.Contains($"id=\"request-notice-{officeAdmission.Id}\">Comentário enviado ao cliente.", reloaded);
        Assert.DoesNotContain($"id=\"request-{portalAdmission.Id}\"", reloaded);
    }

    [Fact]
    public async Task Office_intake_opens_admission_without_a_contact_and_preserves_the_real_actor()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var clientId = await db.Clients.Where(row => row.Id != scenario.ClientId).Select(row => row.Id).SingleAsync();
        Assert.False(await db.ClientContacts.AnyAsync(contact => contact.ClientId == clientId));

        var path = $"/clients/{clientId}/requests/admission";
        var details = await scenario.Admin.GetStringAsync($"/clients/{clientId}");
        Assert.Contains($"href=\"{path}\"", details);
        using var outsidePortfolio = await scenario.Colleague.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, outsidePortfolio.StatusCode);
        var token = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(path));
        var fields = new Dictionary<string, string>
        {
            ["WorkerName"] = "Pessoa fictícia",
            ["JobTitle"] = "Auxiliar de teste",
            ["StartDate"] = "2026-12-15",
            ["__RequestVerificationToken"] = token,
        };
        using var missingChannel = await scenario.Admin.PostAsync(path, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, missingChannel.StatusCode);
        Assert.Contains("Informe o canal de recebimento",
            WebUtility.HtmlDecode(await missingChannel.Content.ReadAsStringAsync()));
        Assert.False(await db.ServiceRequests.AnyAsync(request => request.ClientId == clientId));

        fields["Channel"] = "Phone";
        using var opened = await scenario.Admin.PostAsync(path, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
        var admission = await db.ServiceRequests.AsNoTracking().Include(request => request.Activities)
            .SingleAsync(request => request.ClientId == clientId);
        Assert.Equal(ServiceRequestKind.PayrollAdmission, admission.Kind);
        Assert.Equal("Pessoa fictícia", admission.AdmissionWorkerName);
        Assert.Null(admission.CreatedByContactId);
        Assert.Equal(scenario.AdminId, admission.CreatedByOfficeMemberId);
        Assert.Equal(OfficeIntakeChannel.Phone, admission.IntakeChannel);
        var activity = Assert.Single(admission.Activities);
        Assert.Equal(ServiceRequestActivityType.Opened, activity.Type);
        Assert.Equal(ServiceRequestActorKind.OfficeMember, activity.ActorKind);
        Assert.Equal(scenario.AdminId, activity.ActorId);

        var admissionsPath = $"/clients/{clientId}/requests?admissoes=true";
        Assert.Equal($"{admissionsPath}#request-{admission.Id}", opened.Headers.Location?.OriginalString);
        var list = WebUtility.HtmlDecode(await scenario.Admin.GetStringAsync(admissionsPath));
        Assert.Contains("Aberta pelo escritório", list);
        Assert.Contains("Telefone", list);

        var requestFields = new Dictionary<string, string>
        {
            ["requestId"] = admission.Id.ToString(),
            ["message"] = "Confirme a data prevista de início.",
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(list),
        };
        using var pending = await scenario.Admin.PostAsync(admissionsPath + "&handler=RequestApproval",
            new FormUrlEncodedContent(requestFields));
        Assert.Equal(HttpStatusCode.Redirect, pending.StatusCode);
        var pendingRequest = await db.ServiceRequests.AsNoTracking().SingleAsync(item => item.Id == admission.Id);
        var approvalTime = Assert.IsType<DateTimeOffset>(pendingRequest.ApprovalRequestedAt);
        requestFields.Remove("message");
        requestFields["expectedApproval"] = approvalTime.ToString("O", CultureInfo.InvariantCulture);
        requestFields["approved"] = "false";
        requestFields["confirmedBy"] = "Contato fictício";
        requestFields["confirmedOn"] = approvalTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        requestFields["channel"] = "Message";
        requestFields["evidenceReference"] = "Mensagem de homologação";
        var decisionPath = admissionsPath + "&handler=RecordOfficeApprovalDecision";
        using var recorded = await scenario.Admin.PostAsync(decisionPath, new FormUrlEncodedContent(requestFields));
        Assert.Equal(HttpStatusCode.Redirect, recorded.StatusCode);
        requestFields["approved"] = "true";
        using var repeated = await scenario.Admin.PostAsync(decisionPath, new FormUrlEncodedContent(requestFields));
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);

        var decided = await db.ServiceRequests.AsNoTracking().Include(item => item.Activities)
            .SingleAsync(item => item.Id == admission.Id);
        Assert.Equal(ServiceRequestApprovalStatus.Rejected, decided.ApprovalStatus);
        Assert.Equal(ServiceRequestStatus.InProgress, decided.Status);
        var decision = Assert.Single(decided.Activities, item => item.Type == ServiceRequestActivityType.OfficeDecision);
        Assert.Equal(ServiceRequestActorKind.OfficeMember, decision.ActorKind);
        Assert.Equal(scenario.AdminId, decision.ActorId);
        Assert.Contains("Contato fictício", decision.Message);
        Assert.Contains("Mensagem de homologação", decision.Message);
        Assert.False(await db.ClientContacts.AnyAsync(contact => contact.ClientId == clientId));
    }
}

using System.Net;
using System.Text.RegularExpressions;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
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
        const string requestsPath = "/portal/requests";
        var officeRequestsPath = $"/clients/{scenario.ClientId}/requests";
        var admissionsPath = $"{officeRequestsPath}?admissoes=true";
        const string title = "Admissão — Assistente";
        const string guide = "/guias/checklist-admissao-clt.pdf";
        using var anonymous = Browser(scenario.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        var requestsPage = await portal.GetStringAsync(requestsPath);
        Assert.Contains(path, requestsPage);
        using var genericRequest = await portal.PostAsync(requestsPath, new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Input.Type"] = "Payroll",
                ["Input.Priority"] = "Normal",
                ["Input.Title"] = title,
                ["Input.Description"] = "Solicitação avulsa de teste.",
                ["Input.Kind"] = "PayrollAdmission",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(requestsPage),
            }));
        Assert.Equal(HttpStatusCode.Redirect, genericRequest.StatusCode);
        Assert.DoesNotContain(guide, await portal.GetStringAsync(requestsPath));
        Assert.Contains("Nenhum pedido de admissão deste cliente.",
            WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(admissionsPath)));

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
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var matchingRequests = await db.ServiceRequests.Include(row => row.Activities)
            .Where(row => row.Title == title)
            .ToListAsync();
        Assert.Equal(2, matchingRequests.Count);
        var request = Assert.Single(matchingRequests, row => row.Kind == ServiceRequestKind.PayrollAdmission);
        var generalPayrollRequest = Assert.Single(matchingRequests, row => row.Id != request.Id);
        Assert.Null(generalPayrollRequest.Kind);
        Assert.Null(generalPayrollRequest.AdmissionWorkerName);
        Assert.Null(generalPayrollRequest.AdmissionJobTitle);
        Assert.Null(generalPayrollRequest.AdmissionExpectedStartDate);
        Assert.Equal("Trabalhador fictício", request.AdmissionWorkerName);
        Assert.Equal("Assistente", request.AdmissionJobTitle);
        Assert.Equal(new DateOnly(2026, 12, 1), request.AdmissionExpectedStartDate);
        Assert.Equal($"{requestsPath}#request-{request.Id}", result.Headers.Location?.OriginalString);
        var portalPage = WebUtility.HtmlDecode(await portal.GetStringAsync(requestsPath));
        Assert.Contains($"id=\"request-{request.Id}\"", portalPage);
        Assert.Contains(title, portalPage);
        Assert.Contains("<summary>Checklist de admissão</summary>", portalPage);
        Assert.Single(Regex.Matches(portalPage, Regex.Escape(guide)));
        using var pdf = await portal.GetAsync(guide);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var officePage = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(officeRequestsPath));
        Assert.Contains(title, officePage);
        Assert.Contains("· Admissão", officePage);
        Assert.Contains("aria-label=\"Dados informados na admissão\"", officePage);
        Assert.Contains("<dd>Trabalhador fictício</dd>", officePage);
        Assert.Contains("<dd>Assistente</dd>", officePage);
        Assert.Contains("datetime=\"2026-12-01\"", officePage);
        Assert.Contains("Solicitação avulsa de teste.", officePage);
        Assert.Contains($"id=\"request-{generalPayrollRequest.Id}\"", officePage);
        Assert.Contains("<summary>Checklist de admissão</summary>", officePage);
        Assert.Single(Regex.Matches(officePage, Regex.Escape(guide)));
        Assert.Equal(scenario.ClientId, request.ClientId);
        Assert.Equal(scenario.ContactId, request.CreatedByContactId);
        Assert.Equal(ServiceRequestType.Payroll, request.Type);
        Assert.Equal(ServiceRequestStatus.Open, request.Status);
        Assert.Equal(ServiceRequestActivityType.Opened, Assert.Single(request.Activities).Type);
        Assert.Contains("Trabalhador fictício", request.Description);
        Assert.Contains("01/12/2026", request.Description);
        Assert.True(await db.InternalNotifications.AnyAsync(row => row.ReferenceId == request.Id));

        var attachmentTitle = "Comprovante fictício de admissão";
        using var invalidUpload = new MultipartFormDataContent();
        invalidUpload.Add(new StringContent(request.Id.ToString()), "requestId");
        invalidUpload.Add(new StringContent(attachmentTitle), "attachmentTitle");
        invalidUpload.Add(new StringContent(ExtractAntiforgeryToken(portalPage)), "__RequestVerificationToken");
        var invalidAttachment = new StringContent("sem assinatura PDF");
        invalidUpload.Add(invalidAttachment, "attachmentFile", "invalido.pdf");
        using var invalidRequest = new HttpRequestMessage(HttpMethod.Post, $"{requestsPath}?handler=Attach");
        invalidRequest.Headers.Add("HX-Request", "true");
        invalidRequest.Headers.Add("HX-Target", $"request-attachments-{request.Id}");
        invalidRequest.Content = invalidUpload;
        using var rejected = await portal.SendAsync(invalidRequest);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.True(rejected.Headers.CacheControl?.NoStore == true);
        Assert.Equal("rendered", Assert.Single(rejected.Headers.GetValues("X-Request-Attachment")));
        var rejectedPage = WebUtility.HtmlDecode(await rejected.Content.ReadAsStringAsync());
        Assert.Contains($"id=\"request-attachments-{request.Id}\"", rejectedPage);
        Assert.DoesNotContain("<html", rejectedPage);
        Assert.Contains("não corresponde a um PDF", rejectedPage);
        Assert.Contains($"value=\"{attachmentTitle}\"", rejectedPage);
        Assert.False(await db.ClientDocuments.AnyAsync(row => row.ClientId == scenario.ClientId && row.Title == attachmentTitle));

        using var upload = new MultipartFormDataContent();
        upload.Add(new StringContent(request.Id.ToString()), "requestId");
        upload.Add(new StringContent(attachmentTitle), "attachmentTitle");
        upload.Add(new StringContent(ExtractAntiforgeryToken(portalPage)), "__RequestVerificationToken");
        var attachment = new ByteArrayContent(await pdf.Content.ReadAsByteArrayAsync());
        attachment.Headers.ContentType = new("application/pdf");
        upload.Add(attachment, "attachmentFile", "comprovante.pdf");
        using var attached = await portal.PostAsync($"{requestsPath}?handler=Attach", upload);
        Assert.Equal(HttpStatusCode.Redirect, attached.StatusCode);
        Assert.Equal($"{requestsPath}#request-files-{request.Id}", attached.Headers.Location?.OriginalString);
        var updatedPortal = WebUtility.HtmlDecode(await portal.GetStringAsync(requestsPath));
        Assert.Contains("Comprovante enviado e vinculado", updatedPortal);
        Assert.Contains(attachmentTitle, updatedPortal);
        Assert.Contains("Documento vinculado", updatedPortal);
        var updatedOffice = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(admissionsPath));
        Assert.Contains(attachmentTitle, updatedOffice);
        var documentId = await db.ClientDocuments
            .Where(row => row.ClientId == scenario.ClientId && row.Title == attachmentTitle)
            .Select(row => row.Id)
            .SingleAsync();
        var documentsPath = $"/clients/{scenario.ClientId}/documents";
        Assert.Contains($"href=\"{documentsPath}#document-{documentId}\"", updatedOffice);

        var officeDocuments = await scenario.Colleague.GetStringAsync(documentsPath);
        Assert.Contains($"id=\"document-{documentId}\"", officeDocuments);
        Assert.Contains($"href=\"/clients/{scenario.ClientId}/requests#request-{request.Id}\"", officeDocuments);

        var filteredPage = await scenario.Colleague.GetStringAsync(admissionsPath);
        Assert.Contains($"id=\"request-{request.Id}\"", filteredPage);
        Assert.DoesNotContain($"id=\"request-{generalPayrollRequest.Id}\"", filteredPage);
        Assert.Contains(guide, filteredPage);

        using var fragmentRequest = new HttpRequestMessage(HttpMethod.Get, admissionsPath);
        fragmentRequest.Headers.Add("HX-Request", "true");
        fragmentRequest.Headers.Add("HX-Target", "office-request-results");
        using var fragmentResponse = await scenario.Colleague.SendAsync(fragmentRequest);
        Assert.Equal(HttpStatusCode.OK, fragmentResponse.StatusCode);
        Assert.True(fragmentResponse.Headers.CacheControl?.NoStore ?? false);
        Assert.Contains("HX-Request", fragmentResponse.Headers.Vary);
        var fragment = await fragmentResponse.Content.ReadAsStringAsync();
        Assert.Contains("id=\"office-request-results\"", fragment);
        Assert.DoesNotContain("<html", fragment);
        Assert.Contains($"id=\"request-{request.Id}\"", fragment);
        Assert.DoesNotContain($"id=\"request-{generalPayrollRequest.Id}\"", fragment);

        using var commentResult = await scenario.Colleague.PostAsync(
            $"{admissionsPath}&handler=Comment", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["requestId"] = request.Id.ToString(),
                ["message"] = "Admissão em conferência.",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(filteredPage),
            }));
        Assert.Equal(HttpStatusCode.Redirect, commentResult.StatusCode);
        Assert.Equal($"{admissionsPath}#request-{request.Id}", commentResult.Headers.Location?.OriginalString);
        var updatedAdmissions = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(admissionsPath));
        Assert.Contains($"id=\"request-notice-{request.Id}\">Comentário enviado ao cliente.", updatedAdmissions);

        using var generalCommentResult = await scenario.Colleague.PostAsync(
            $"{officeRequestsPath}?handler=Comment", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["requestId"] = generalPayrollRequest.Id.ToString(),
                ["message"] = "Pedido avulso em conferência.",
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(officePage),
            }));
        Assert.Equal(HttpStatusCode.Redirect, generalCommentResult.StatusCode);
        Assert.Equal($"{officeRequestsPath}#request-{generalPayrollRequest.Id}",
            generalCommentResult.Headers.Location?.OriginalString);
        var updatedRequests = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(officeRequestsPath));
        Assert.Contains($"id=\"request-notice-{generalPayrollRequest.Id}\">Comentário enviado ao cliente.", updatedRequests);
        Assert.DoesNotContain($"id=\"request-notice-{request.Id}\"", updatedRequests);
        var reloadedRequests = await scenario.Colleague.GetStringAsync(officeRequestsPath);
        Assert.DoesNotContain($"id=\"request-notice-{generalPayrollRequest.Id}\"", reloadedRequests);
        var intakeRefusal = await Assert.ThrowsAsync<PostgresException>(() =>
            db.GetService<IMigrator>().MigrateAsync("AddAdmissionReview"));
        Assert.Contains("Preserve os dados estruturados de admissão", intakeRefusal.MessageText);
    }

    [Fact]
    public async Task Admission_review_preserves_independent_items_and_hides_internal_history_from_the_portal()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        const string intakePath = "/portal/requests/admission";
        const string title = "Admissão — Auxiliar fictício";
        using var opened = await portal.PostAsync(intakePath, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["WorkerName"] = "Pessoa fictícia",
            ["JobTitle"] = "Auxiliar fictício",
            ["StartDate"] = "2026-12-15",
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(await portal.GetStringAsync(intakePath)),
        }));
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);

        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var request = await db.ServiceRequests.AsNoTracking().SingleAsync(row => row.Title == title);
        Assert.Equal(AdmissionChecklistItem.None, request.AdmissionReviewedItems);
        var path = $"/clients/{scenario.ClientId}/requests?admissoes=true";
        var officeToken = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(path));
        var colleagueToken = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(path));

        Task<HttpResponseMessage> Review(HttpClient client, string token, Guid requestId,
            string item, bool reviewed) => client.PostAsync(
            $"{path}&handler=ReviewAdmission", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["requestId"] = requestId.ToString(),
                ["item"] = item,
                ["reviewed"] = reviewed ? "true" : "false",
                ["__RequestVerificationToken"] = token,
            }));

        var saved = await Task.WhenAll(
            Review(scenario.Admin, officeToken, request.Id, "WorkerDetails", true),
            Review(scenario.Colleague, colleagueToken, request.Id, "MedicalExam", true));
        Assert.All(saved, response =>
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal($"{path}#request-{request.Id}", response.Headers.Location?.OriginalString);
            }
        });
        var reviewed = await db.ServiceRequests.AsNoTracking().SingleAsync(row => row.Id == request.Id);
        Assert.Equal(AdmissionChecklistItem.WorkerDetails | AdmissionChecklistItem.MedicalExam,
            reviewed.AdmissionReviewedItems);

        using var repeated = await Review(scenario.Admin, officeToken, request.Id, "MedicalExam", true);
        Assert.Equal(HttpStatusCode.Redirect, repeated.StatusCode);
        using var undone = await Review(scenario.Admin, officeToken, request.Id, "WorkerDetails", false);
        Assert.Equal(HttpStatusCode.Redirect, undone.StatusCode);
        using var generalRejected = await Review(scenario.Admin, officeToken, scenario.RequestId, "MedicalExam", true);
        Assert.Equal(HttpStatusCode.OK, generalRejected.StatusCode);
        Assert.Contains("exclusiva dos pedidos de admissão",
            WebUtility.HtmlDecode(await generalRejected.Content.ReadAsStringAsync()));

        var final = await db.ServiceRequests.AsNoTracking().Include(row => row.Activities)
            .SingleAsync(row => row.Id == request.Id);
        Assert.Equal(AdmissionChecklistItem.MedicalExam, final.AdmissionReviewedItems);
        Assert.Equal(ServiceRequestStatus.Open, final.Status);
        var history = final.Activities.Where(row => row.Type == ServiceRequestActivityType.AdmissionReviewed).ToArray();
        Assert.Equal(3, history.Length);
        Assert.Contains(history, row => row.ActorId == scenario.MemberId && row.Message == "Conferido — Exame admissional.");
        var officePage = WebUtility.HtmlDecode(await scenario.Admin.GetStringAsync(path));
        Assert.Contains("Conferência desfeita — Cadastro do trabalhador.", officePage);
        var portalPage = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/requests"));
        Assert.Contains("Checklist de admissão", portalPage);
        Assert.DoesNotContain("Conferência do escritório", portalPage);
        Assert.DoesNotContain("Conferido — Exame admissional.", portalPage);
    }

    [Fact]
    public async Task Planned_employment_tracks_external_attempts_and_pins_a_linked_receipt_version()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        const string intake = "/portal/requests/admission";
        var office = $"/clients/{scenario.ClientId}/requests?admissoes=true";
        var payrollPath = $"/clients/{scenario.ClientId}/payroll";
        Assert.Contains("Nenhum trabalhador cadastrado",
            WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(payrollPath)));
        using var portalPayroll = await portal.GetAsync(payrollPath);
        Assert.Contains(portalPayroll.StatusCode,
            new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        var portalToken = ExtractAntiforgeryToken(await portal.GetStringAsync(intake));
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();

        async Task<Guid> Open(string job)
        {
            using var response = await portal.PostAsync(intake, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["WorkerName"] = "Trabalhador de teste",
                ["JobTitle"] = job,
                ["StartDate"] = "2026-12-15",
                ["__RequestVerificationToken"] = portalToken,
            }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            return await db.ServiceRequests.Where(row => row.ClientId == scenario.ClientId && row.AdmissionJobTitle == job)
                .Select(row => row.Id).SingleAsync();
        }

        var first = await Open("Auxiliar");
        var second = await Open("Assistente");
        var token = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(office));
        async Task Register(Guid requestId, string worker)
        {
            using var response = await scenario.Colleague.PostAsync($"{office}&handler=RegisterEmployment",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = requestId.ToString(),
                    ["worker"] = worker,
                    ["__RequestVerificationToken"] = token,
                }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal($"{office}#request-{requestId}", response.Headers.Location?.OriginalString);
        }

        await Register(first, "new");
        await Register(first, "new");
        var worker = await db.Set<PayrollWorker>().SingleAsync();
        await Register(second, worker.Id.ToString());

        Assert.Equal(1, await db.Set<PayrollWorker>().CountAsync());
        var links = await db.Set<PayrollEmployment>().OrderBy(row => row.JobTitle).ToArrayAsync();
        Assert.Equal(2, links.Length);
        Assert.All(links, link =>
        {
            Assert.Equal(worker.Id, link.WorkerId);
            Assert.Equal(scenario.ClientId, link.ClientId);
            Assert.Equal(new DateOnly(2026, 12, 15), link.ExpectedStartDate);
        });
        Assert.Equal(new[] { "Assistente", "Auxiliar" }, links.Select(link => link.JobTitle));
        using var payroll = await scenario.Colleague.GetAsync(payrollPath);
        Assert.Equal(HttpStatusCode.OK, payroll.StatusCode);
        Assert.True(payroll.Headers.CacheControl?.NoStore ?? false);
        var roster = WebUtility.HtmlDecode(await payroll.Content.ReadAsStringAsync());
        Assert.Contains($"id=\"payroll-worker-{worker.Id}\"", roster);
        Assert.Contains("Trabalhador de teste", roster);
        Assert.Contains("<strong>Assistente</strong>", roster);
        Assert.Contains("<strong>Auxiliar</strong>", roster);
        Assert.Contains("datetime=\"2026-12-15\"", roster);
        Assert.Contains($"href=\"{office}#request-{first}\"", roster);
        Assert.Contains($"href=\"{office}#request-{second}\"", roster);
        Assert.Equal(2, await db.ServiceRequestActivities.CountAsync(activity =>
            activity.Type == ServiceRequestActivityType.EmploymentRecorded && activity.ActorId == scenario.MemberId));

        async Task<HttpResponseMessage> RecordExternal(int version, string status, string reference = "") =>
            await scenario.Colleague.PostAsync($"{office}&handler=RecordExternalAdmission",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = first.ToString(),
                    ["expectedVersion"] = version.ToString(),
                    ["status"] = status,
                    ["reference"] = reference,
                    ["__RequestVerificationToken"] = token,
                }));

        using var beforeSend = await RecordExternal(0, "Accepted");
        Assert.Equal(HttpStatusCode.OK, beforeSend.StatusCode);
        using var sent = await RecordExternal(0, "Sent", "LOTE-001");
        Assert.Equal(HttpStatusCode.Redirect, sent.StatusCode);
        Assert.Equal($"{office}#request-{first}", sent.Headers.Location?.OriginalString);
        using var rejected = await RecordExternal(1, "Rejected", "Pendência de cadastro");
        Assert.Equal(HttpStatusCode.Redirect, rejected.StatusCode);
        using var resent = await RecordExternal(2, "Sent", "LOTE-002");
        Assert.Equal(HttpStatusCode.Redirect, resent.StatusCode);
        using var stale = await RecordExternal(1, "Accepted", "RETORNO-ANTIGO");
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Contains("processamento externo mudou",
            WebUtility.HtmlDecode(await stale.Content.ReadAsStringAsync()));

        const string receiptTitle = "Comprovante fictício do retorno";
        using var upload = new MultipartFormDataContent();
        upload.Add(new StringContent(first.ToString()), "requestId");
        upload.Add(new StringContent(receiptTitle), "title");
        upload.Add(new StringContent("Payroll"), "category");
        upload.Add(new StringContent(token), "__RequestVerificationToken");
        var receiptBytes = System.Text.Encoding.UTF8.GetBytes("%PDF-1.7\nRetorno fictício\n%%EOF");
        var pdf = new ByteArrayContent(receiptBytes);
        pdf.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        upload.Add(pdf, "file", "retorno.pdf");
        using var attached = await scenario.Colleague.PostAsync($"{office}&handler=UploadDocument", upload);
        Assert.Equal(HttpStatusCode.Redirect, attached.StatusCode);
        var receiptDocumentId = await db.ClientDocuments.Where(document => document.ClientId == scenario.ClientId
            && document.Title == receiptTitle).Select(document => document.Id).SingleAsync();
        var receiptVersionId = await db.ClientDocumentVersions.Where(version => version.DocumentId == receiptDocumentId)
            .Select(version => version.Id).SingleAsync();

        Task<HttpResponseMessage> IndicateReceipt(Guid requestId, Guid? selectedVersion = null, Guid? expectedVersion = null) =>
            scenario.Colleague.PostAsync($"{office}&handler=RecordAdmissionReceipt",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = requestId.ToString(),
                    ["versionId"] = (selectedVersion ?? receiptVersionId).ToString(),
                    ["expectedVersionId"] = expectedVersion?.ToString() ?? "",
                    ["__RequestVerificationToken"] = token,
                }));
        using var pendingReceipt = await IndicateReceipt(first);
        Assert.Equal(HttpStatusCode.OK, pendingReceipt.StatusCode);
        Assert.Contains("Registre um retorno aceito",
            WebUtility.HtmlDecode(await pendingReceipt.Content.ReadAsStringAsync()));
        var pendingDeliveriesPath = office + "&entregaPendente=true";
        var awaitingReturn = await scenario.Colleague.GetStringAsync(pendingDeliveriesPath);
        Assert.DoesNotContain($"id=\"request-{first}\"", awaitingReturn);

        using var accepted = await RecordExternal(3, "Accepted");
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        var awaitingReceipt = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(pendingDeliveriesPath));
        Assert.Contains($"id=\"request-{first}\"", awaitingReceipt);
        Assert.DoesNotContain($"id=\"request-{second}\"", awaitingReceipt);
        Assert.Contains("Nenhum comprovante indicado.", awaitingReceipt);
        var payrollAwaitingReceipt = await scenario.Colleague.GetStringAsync(payrollPath);
        var decodedPayroll = WebUtility.HtmlDecode(payrollAwaitingReceipt);
        Assert.Contains("Comprovante a indicar", decodedPayroll);
        Assert.Contains("Entregas pendentes (1)", decodedPayroll);
        Assert.Contains($"href=\"{pendingDeliveriesPath}\"", decodedPayroll, StringComparison.OrdinalIgnoreCase);
        var filteredPayrollPath = $"{payrollPath}?trabalhador={worker.Id}&entregaPendente=true";
        var filteredRoster = await scenario.Colleague.GetStringAsync(filteredPayrollPath);
        Assert.Contains($"id=\"payroll-employment-{first}\"", filteredRoster);
        Assert.DoesNotContain($"id=\"payroll-employment-{second}\"", filteredRoster);
        var noMatchingWorker = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(
            $"{payrollPath}?trabalhador={Guid.NewGuid()}"));
        Assert.DoesNotContain($"id=\"payroll-worker-{worker.Id}\"", noMatchingWorker);
        Assert.Contains("Nenhum vínculo corresponde aos filtros selecionados.", noMatchingWorker);

        var payrollToken = ExtractAntiforgeryToken(filteredRoster);
        Task<HttpResponseMessage> PlanJobChange(Guid requestId, string title, string date, bool keepFilters = false) =>
            scenario.Colleague.PostAsync(keepFilters
                ? $"{filteredPayrollPath}&handler=PlanJobChange"
                : $"{payrollPath}?handler=PlanJobChange",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = requestId.ToString(),
                    ["jobTitle"] = title,
                    ["effectiveDate"] = date,
                    ["__RequestVerificationToken"] = payrollToken,
                }));

        using var unacceptedChange = await PlanJobChange(second, "Analista", "2027-01-10");
        Assert.Equal(HttpStatusCode.OK, unacceptedChange.StatusCode);
        Assert.Contains("vínculo precisa ter retorno aceito",
            WebUtility.HtmlDecode(await unacceptedChange.Content.ReadAsStringAsync()));
        using var prematureChange = await PlanJobChange(first, "Analista", "2026-12-14");
        Assert.Equal(HttpStatusCode.OK, prematureChange.StatusCode);
        Assert.Contains("igual ou posterior ao início do vínculo",
            WebUtility.HtmlDecode(await prematureChange.Content.ReadAsStringAsync()));
        using var plannedChange = await PlanJobChange(first, "Analista", "2027-01-10", keepFilters: true);
        Assert.Equal(HttpStatusCode.Redirect, plannedChange.StatusCode);
        var filteredLocation = plannedChange.Headers.Location?.OriginalString;
        Assert.NotNull(filteredLocation);
        Assert.Contains($"trabalhador={worker.Id}", filteredLocation);
        Assert.Contains("entregaPendente=true", filteredLocation);
        Assert.EndsWith($"#payroll-employment-{first}", filteredLocation);
        var filteredConfirmation = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(filteredLocation));
        Assert.Contains("Alteração de cargo prevista registrada.", filteredConfirmation);
        Assert.DoesNotContain($"id=\"payroll-employment-{second}\"", filteredConfirmation);
        using var repeatedChange = await PlanJobChange(first, "Analista", "2027-01-10");
        Assert.Equal(HttpStatusCode.Redirect, repeatedChange.StatusCode);
        Assert.Equal($"{payrollPath}#payroll-employment-{first}", repeatedChange.Headers.Location?.OriginalString);
        using var conflictingChange = await PlanJobChange(first, "Supervisor", "2027-01-10");
        Assert.Equal(HttpStatusCode.OK, conflictingChange.StatusCode);
        Assert.Contains("Já existe uma alteração de cargo",
            WebUtility.HtmlDecode(await conflictingChange.Content.ReadAsStringAsync()));
        var savedChange = await db.Set<PayrollJobChange>().AsNoTracking().SingleAsync();
        Assert.Equal(first, savedChange.EmploymentRequestId);
        Assert.Equal(scenario.MemberId, savedChange.RecordedById);
        Assert.Equal("Analista", savedChange.JobTitle);
        Assert.Equal(new DateOnly(2027, 1, 10), savedChange.EffectiveDate);
        var revisedRoster = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(payrollPath));
        Assert.Contains("<strong>Auxiliar</strong>", revisedRoster);
        Assert.Contains("<strong>Analista</strong>", revisedRoster);
        Assert.Contains("datetime=\"2027-01-10\"", revisedRoster);
        Task<HttpResponseMessage> CancelJobChange(int revision, string reason, bool keepFilters = false) =>
            scenario.Colleague.PostAsync(keepFilters
                ? $"{filteredPayrollPath}&handler=CancelJobChange"
                : $"{payrollPath}?handler=CancelJobChange",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = first.ToString(),
                    ["effectiveDate"] = "2027-01-10",
                    ["revision"] = revision.ToString(),
                    ["reason"] = reason,
                    ["__RequestVerificationToken"] = payrollToken,
                }));
        using var emptyReason = await CancelJobChange(1, "");
        Assert.Equal(HttpStatusCode.OK, emptyReason.StatusCode);
        Assert.Contains("Informe um motivo de cancelamento",
            WebUtility.HtmlDecode(await emptyReason.Content.ReadAsStringAsync()));
        const string reason = "Cargo informado incorretamente.";
        using var cancelled = await CancelJobChange(1, reason, keepFilters: true);
        Assert.Equal(HttpStatusCode.Redirect, cancelled.StatusCode);
        Assert.Equal(filteredLocation, cancelled.Headers.Location?.OriginalString);
        using var corrected = await PlanJobChange(first, "Supervisor", "2027-01-10");
        Assert.Equal(HttpStatusCode.Redirect, corrected.StatusCode);
        using var lateCancellation = await CancelJobChange(1, "Reenvio");
        Assert.Equal(HttpStatusCode.Redirect, lateCancellation.StatusCode);
        var revisions = await db.Set<PayrollJobChange>().AsNoTracking().OrderBy(change => change.Revision).ToArrayAsync();
        Assert.Equal(2, revisions.Length);
        Assert.Equal("Analista", revisions[0].JobTitle);
        Assert.NotNull(revisions[0].CancelledAt);
        Assert.Equal(scenario.MemberId, revisions[0].CancelledById);
        Assert.Equal(reason, revisions[0].CancellationReason);
        Assert.Equal("Supervisor", revisions[1].JobTitle);
        Assert.Null(revisions[1].CancelledAt);
        var correctedRoster = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(payrollPath));
        Assert.Contains("Previsão cancelada", correctedRoster);
        Assert.Contains(reason, correctedRoster);
        Assert.Contains("<strong>Supervisor</strong>", correctedRoster);

        Task<HttpResponseMessage> ConfirmJobChange(int revision, string reference) =>
            scenario.Colleague.PostAsync($"{filteredPayrollPath}&handler=ConfirmJobChange",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = first.ToString(),
                    ["effectiveDate"] = "2027-01-10",
                    ["revision"] = revision.ToString(),
                    ["reference"] = reference,
                    ["__RequestVerificationToken"] = payrollToken,
                }));
        using var confirmCancelled = await ConfirmJobChange(1, "FOLHA-01");
        Assert.Equal(HttpStatusCode.OK, confirmCancelled.StatusCode);
        Assert.Contains("Uma previsão cancelada não pode ser confirmada",
            WebUtility.HtmlDecode(await confirmCancelled.Content.ReadAsStringAsync()));
        using var confirmedJob = await ConfirmJobChange(2, " FOLHA-01 ");
        Assert.Equal(HttpStatusCode.Redirect, confirmedJob.StatusCode);
        Assert.Equal(filteredLocation, confirmedJob.Headers.Location?.OriginalString);
        var jobConfirmation = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(filteredLocation));
        Assert.Contains("Confirmação da alteração registrada.", jobConfirmation);
        Assert.Contains("Confirmada conforme o sistema de folha", jobConfirmation);
        Assert.Contains("Referência FOLHA-01", jobConfirmation);
        Assert.DoesNotContain("Registrar confirmação na folha", jobConfirmation);

        using var repeatConfirmation = await ConfirmJobChange(2, "FOLHA-01");
        Assert.Equal(HttpStatusCode.Redirect, repeatConfirmation.StatusCode);
        using var conflictingConfirmation = await ConfirmJobChange(2, "FOLHA-02");
        Assert.Equal(HttpStatusCode.OK, conflictingConfirmation.StatusCode);
        Assert.Contains("já foi confirmada com outra referência",
            WebUtility.HtmlDecode(await conflictingConfirmation.Content.ReadAsStringAsync()));
        using var cancelConfirmed = await CancelJobChange(2, "Substituir referência");
        Assert.Equal(HttpStatusCode.OK, cancelConfirmed.StatusCode);
        Assert.Contains("Uma alteração confirmada não pode ser cancelada como previsão",
            WebUtility.HtmlDecode(await cancelConfirmed.Content.ReadAsStringAsync()));
        var confirmation = await db.Set<PayrollJobChange>().AsNoTracking()
            .SingleAsync(change => change.EmploymentRequestId == first && change.Revision == 2);
        Assert.Equal(scenario.MemberId, confirmation.ConfirmedById);
        Assert.NotNull(confirmation.ConfirmedAt);
        Assert.Equal("FOLHA-01", confirmation.ConfirmationReference);
        Assert.Null(confirmation.CancelledAt);
        Assert.Equal("Auxiliar", await db.Set<PayrollEmployment>().Where(row => row.RequestId == first)
            .Select(row => row.JobTitle).SingleAsync());
        Task<HttpResponseMessage> PostVacation(string handler, Guid requestId, Dictionary<string, string> fields)
        {
            fields["requestId"] = requestId.ToString();
            fields["__RequestVerificationToken"] = payrollToken;
            return scenario.Colleague.PostAsync($"{filteredPayrollPath}&handler={handler}", new FormUrlEncodedContent(fields));
        }

        Task<HttpResponseMessage> PlanVacation(Guid requestId, string start, string end) =>
            PostVacation("PlanVacation", requestId, new() { ["startDate"] = start, ["endDate"] = end });

        using var invalidVacation = await PlanVacation(first, "2027-03-20", "2027-03-10");
        Assert.Equal(HttpStatusCode.OK, invalidVacation.StatusCode);
        Assert.Contains("Informe um período válido", WebUtility.HtmlDecode(await invalidVacation.Content.ReadAsStringAsync()));
        using var unacceptedVacation = await PlanVacation(second, "2027-03-10", "2027-03-19");
        Assert.Equal(HttpStatusCode.OK, unacceptedVacation.StatusCode);
        Assert.Contains("vínculo precisa ter retorno aceito", WebUtility.HtmlDecode(await unacceptedVacation.Content.ReadAsStringAsync()));

        var vacationAttempts = await Task.WhenAll(
            PlanVacation(first, "2027-03-10", "2027-03-19"),
            PlanVacation(first, "2027-03-10", "2027-03-19"));
        foreach (var response in vacationAttempts)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal(filteredLocation, response.Headers.Location?.OriginalString);
            }
        }

        var vacation = await db.Set<PayrollVacation>().AsNoTracking().SingleAsync(row => row.EmploymentRequestId == first);
        Assert.Equal(scenario.MemberId, vacation.RecordedById);
        Assert.Null(vacation.CancelledAt);
        using var overlapVacation = await PlanVacation(first, "2027-03-19", "2027-03-20");
        Assert.Equal(HttpStatusCode.OK, overlapVacation.StatusCode);
        Assert.Contains("coincide com outro planejamento", WebUtility.HtmlDecode(await overlapVacation.Content.ReadAsStringAsync()));
        using var wrongVacationEmployment = await PostVacation("CancelVacation", second,
            new() { ["vacationId"] = vacation.Id.ToString(), ["reason"] = "Não pertence a este vínculo" });
        Assert.Equal(HttpStatusCode.OK, wrongVacationEmployment.StatusCode);
        Assert.Contains("Planejamento de férias não encontrado",
            WebUtility.HtmlDecode(await wrongVacationEmployment.Content.ReadAsStringAsync()));
        using var cancelledVacation = await PostVacation("CancelVacation", first,
            new() { ["vacationId"] = vacation.Id.ToString(), ["reason"] = "Ajustar período" });
        Assert.Equal(HttpStatusCode.Redirect, cancelledVacation.StatusCode);
        using var rescheduledVacation = await PlanVacation(first, "2027-03-19", "2027-03-21");
        Assert.Equal(HttpStatusCode.Redirect, rescheduledVacation.StatusCode);
        var vacationHistory = await db.Set<PayrollVacation>().AsNoTracking().Where(row => row.EmploymentRequestId == first)
            .OrderBy(row => row.StartDate).ToArrayAsync();
        Assert.Equal(2, vacationHistory.Length);
        Assert.Equal("Ajustar período", vacationHistory[0].CancellationReason);
        Assert.Equal(scenario.MemberId, vacationHistory[0].CancelledById);
        Assert.Null(vacationHistory[1].CancelledAt);
        var vacationRoster = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(filteredLocation));
        Assert.Contains("Ajustar período", vacationRoster);
        Assert.Contains("21/03/2027", vacationRoster);

        Task<HttpResponseMessage> ConfirmVacation(Guid requestId, Guid vacationId, string reference) =>
            PostVacation("ConfirmVacation", requestId, new()
            {
                ["vacationId"] = vacationId.ToString(),
                ["reference"] = reference,
            });

        using var cancelledVacationConfirmation = await ConfirmVacation(first, vacationHistory[0].Id, "FOL-001");
        Assert.Equal(HttpStatusCode.OK, cancelledVacationConfirmation.StatusCode);
        Assert.Contains("cancelado não pode ser confirmado",
            WebUtility.HtmlDecode(await cancelledVacationConfirmation.Content.ReadAsStringAsync()));

        var plannedVacationId = vacationHistory[1].Id;
        using var wrongVacationConfirmation = await ConfirmVacation(second, plannedVacationId, "FOL-001");
        Assert.Equal(HttpStatusCode.OK, wrongVacationConfirmation.StatusCode);
        Assert.Contains("Planejamento de férias não encontrado",
            WebUtility.HtmlDecode(await wrongVacationConfirmation.Content.ReadAsStringAsync()));
        using var confirmedVacation = await ConfirmVacation(first, plannedVacationId, " FOL-001 ");
        Assert.Equal(HttpStatusCode.Redirect, confirmedVacation.StatusCode);
        Assert.Equal(filteredLocation, confirmedVacation.Headers.Location?.OriginalString);
        var confirmedVacationRoster = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(filteredLocation));
        Assert.Contains("Confirmação de férias registrada.", confirmedVacationRoster);
        Assert.Contains("Confirmado conforme o sistema de folha", confirmedVacationRoster);
        Assert.Contains("Referência FOL-001", confirmedVacationRoster);

        var savedVacationConfirmation = await db.Set<PayrollVacation>().AsNoTracking()
            .SingleAsync(row => row.Id == plannedVacationId);
        Assert.Equal(scenario.MemberId, savedVacationConfirmation.ConfirmedById);
        Assert.NotNull(savedVacationConfirmation.ConfirmedAt);
        using var repeatVacationConfirmation = await ConfirmVacation(first, plannedVacationId, "FOL-001");
        Assert.Equal(HttpStatusCode.Redirect, repeatVacationConfirmation.StatusCode);
        using var conflictingVacationConfirmation = await ConfirmVacation(first, plannedVacationId, "FOL-002");
        Assert.Equal(HttpStatusCode.OK, conflictingVacationConfirmation.StatusCode);
        Assert.Contains("já foi confirmado com outra referência",
            WebUtility.HtmlDecode(await conflictingVacationConfirmation.Content.ReadAsStringAsync()));
        using var cancelConfirmedVacation = await PostVacation("CancelVacation", first,
            new() { ["vacationId"] = plannedVacationId.ToString(), ["reason"] = "Corrigir datas" });
        Assert.Equal(HttpStatusCode.OK, cancelConfirmedVacation.StatusCode);
        Assert.Contains("confirmado não pode ser cancelado como planejamento",
            WebUtility.HtmlDecode(await cancelConfirmedVacation.Content.ReadAsStringAsync()));
        var preservedVacationConfirmation = await db.Set<PayrollVacation>().AsNoTracking()
            .SingleAsync(row => row.Id == plannedVacationId);
        Assert.Equal(savedVacationConfirmation.ConfirmedAt, preservedVacationConfirmation.ConfirmedAt);
        Assert.Equal("FOL-001", preservedVacationConfirmation.ConfirmationReference);
        Assert.Null(preservedVacationConfirmation.CancelledAt);

        using var crossingMonthVacation = await PlanVacation(first, "2027-04-30", "2027-05-03");
        Assert.Equal(HttpStatusCode.Redirect, crossingMonthVacation.StatusCode);
        var crossingMonthId = await db.Set<PayrollVacation>().AsNoTracking()
            .Where(row => row.EmploymentRequestId == first && row.StartDate == new DateOnly(2027, 4, 30))
            .Select(row => row.Id).SingleAsync();
        var vacationCalendarPath = $"{payrollPath}/vacations";
        var marchCalendar = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync($"{vacationCalendarPath}?periodo=2027-03"));
        Assert.Contains($"id=\"vacation-calendar-{plannedVacationId}\"", marchCalendar);
        Assert.DoesNotContain($"id=\"vacation-calendar-{vacationHistory[0].Id}\"", marchCalendar);
        Assert.DoesNotContain($"id=\"vacation-calendar-{crossingMonthId}\"", marchCalendar);
        Assert.Contains("Confirmado na folha", marchCalendar);
        Assert.Contains($"href=\"{payrollPath}?trabalhador={worker.Id}#payroll-vacation-{first}\"", marchCalendar);
        foreach (var month in new[] { "2027-04", "2027-05" })
        {
            var calendar = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync($"{vacationCalendarPath}?periodo={month}"));
            Assert.Contains($"id=\"vacation-calendar-{crossingMonthId}\"", calendar);
            Assert.Contains("Planejado", calendar);
        }
        var juneCalendar = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync($"{vacationCalendarPath}?periodo=2027-06"));
        Assert.Contains("Nenhum período de férias ativo neste mês", juneCalendar);
        var invalidCalendar = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync($"{vacationCalendarPath}?periodo=2027-13"));
        Assert.Contains("Informe um mês e um ano válidos.", invalidCalendar);
        using var portalCalendar = await portal.GetAsync(vacationCalendarPath);
        Assert.Contains(portalCalendar.StatusCode,
            new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });

        var absencePath = $"{payrollPath}/employments/{first}/absences";
        var unacceptedAbsencePath = $"{payrollPath}/employments/{second}/absences";
        var absencePage = await scenario.Colleague.GetStringAsync(absencePath);
        Assert.Contains("Nenhum afastamento neste vínculo", WebUtility.HtmlDecode(absencePage));
        var absenceToken = ExtractAntiforgeryToken(absencePage);
        Task<HttpResponseMessage> PostAbsence(string path, string handler, params (string Name, string Value)[] fields)
        {
            var data = fields.ToDictionary(field => field.Name, field => field.Value);
            data["__RequestVerificationToken"] = absenceToken;
            return scenario.Colleague.PostAsync($"{path}?handler={handler}", new FormUrlEncodedContent(data));
        }

        using var rejectedAbsencePage = await scenario.Colleague.GetAsync(unacceptedAbsencePath);
        Assert.Equal(HttpStatusCode.NotFound, rejectedAbsencePage.StatusCode);
        using var invalidAbsence = await PostAbsence(absencePath, "Start", ("startDate", "2026-12-01"));
        Assert.Equal(HttpStatusCode.OK, invalidAbsence.StatusCode);
        Assert.Contains("deve começar na data de início do vínculo",
            WebUtility.HtmlDecode(await invalidAbsence.Content.ReadAsStringAsync()));

        using var openedAbsence = await PostAbsence(absencePath, "Start", ("startDate", "2027-06-03"));
        Assert.Equal(HttpStatusCode.Redirect, openedAbsence.StatusCode);
        Assert.Equal(absencePath, openedAbsence.Headers.Location?.OriginalString);
        using var duplicateAbsence = await PostAbsence(absencePath, "Start", ("startDate", "2027-06-03"));
        Assert.Equal(HttpStatusCode.Redirect, duplicateAbsence.StatusCode);
        using var concurrentPeriod = await PostAbsence(absencePath, "Start", ("startDate", "2027-06-04"));
        Assert.Equal(HttpStatusCode.OK, concurrentPeriod.StatusCode);
        Assert.Contains("Já existe um afastamento em aberto",
            WebUtility.HtmlDecode(await concurrentPeriod.Content.ReadAsStringAsync()));
        var absence = await db.Set<PayrollAbsence>().AsNoTracking().SingleAsync(row => row.EmploymentRequestId == first);
        Assert.Equal(scenario.MemberId, absence.RecordedById);
        Assert.Null(absence.LastDay);

        using var closedAbsence = await PostAbsence(absencePath, "Close", ("absenceId", absence.Id.ToString()), ("lastDay", "2027-06-04"));
        Assert.Equal(HttpStatusCode.Redirect, closedAbsence.StatusCode);
        using var replayedClose = await PostAbsence(absencePath, "Close", ("absenceId", absence.Id.ToString()), ("lastDay", "2027-06-04"));
        Assert.Equal(HttpStatusCode.Redirect, replayedClose.StatusCode);
        using var differentClose = await PostAbsence(absencePath, "Close", ("absenceId", absence.Id.ToString()), ("lastDay", "2027-06-05"));
        Assert.Equal(HttpStatusCode.OK, differentClose.StatusCode);
        Assert.Contains("já foi encerrado com outra data", WebUtility.HtmlDecode(await differentClose.Content.ReadAsStringAsync()));
        var savedAbsence = await db.Set<PayrollAbsence>().AsNoTracking().SingleAsync(row => row.Id == absence.Id);
        Assert.Equal(scenario.MemberId, savedAbsence.ClosedById);
        Assert.Equal(new DateOnly(2027, 6, 4), savedAbsence.LastDay);
        Assert.NotNull(savedAbsence.ClosedAt);
        var closedAbsencePage = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(absencePath));
        Assert.Contains("Último dia em 04/06/2027", closedAbsencePage);
        using var overlappingClosedAbsence = await PostAbsence(absencePath, "Start", ("startDate", "2027-06-04"));
        Assert.Equal(HttpStatusCode.OK, overlappingClosedAbsence.StatusCode);
        using var followingAbsence = await PostAbsence(absencePath, "Start", ("startDate", "2027-06-05"));
        Assert.Equal(HttpStatusCode.Redirect, followingAbsence.StatusCode);

        Task<HttpResponseMessage> RecordTermination(string lastDay) =>
            scenario.Colleague.PostAsync($"{filteredPayrollPath}&handler=RecordTermination",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = first.ToString(),
                    ["lastDay"] = lastDay,
                    ["reference"] = "RESC-TESTE",
                    ["__RequestVerificationToken"] = payrollToken,
                }));
        using var blockedTermination = await RecordTermination("2027-06-30");
        Assert.Equal(HttpStatusCode.OK, blockedTermination.StatusCode);
        Assert.Contains("Confira os afastamentos", WebUtility.HtmlDecode(await blockedTermination.Content.ReadAsStringAsync()));
        var openAbsence = await db.Set<PayrollAbsence>().AsNoTracking().SingleAsync(row => row.EmploymentRequestId == first && row.LastDay == null);
        using var finalAbsence = await PostAbsence(absencePath, "Close", ("absenceId", openAbsence.Id.ToString()), ("lastDay", "2027-06-06"));
        Assert.Equal(HttpStatusCode.Redirect, finalAbsence.StatusCode);
        using var terminated = await RecordTermination("2027-06-30");
        Assert.Equal(HttpStatusCode.Redirect, terminated.StatusCode);
        Assert.Equal(filteredLocation, terminated.Headers.Location?.OriginalString);
        using var terminationReplay = await RecordTermination("2027-06-30");
        Assert.Equal(HttpStatusCode.Redirect, terminationReplay.StatusCode);
        using var lateVacation = await PlanVacation(first, "2027-07-01", "2027-07-03");
        Assert.Equal(HttpStatusCode.OK, lateVacation.StatusCode);
        Assert.Contains("ultrapassa o último dia", WebUtility.HtmlDecode(await lateVacation.Content.ReadAsStringAsync()));
        var endedEmployment = await db.Set<PayrollEmployment>().AsNoTracking().SingleAsync(row => row.RequestId == first);
        Assert.Equal(new DateOnly(2027, 6, 30), endedEmployment.TerminationDate);
        Assert.Equal(scenario.MemberId, endedEmployment.TerminationRecordedById);
        Assert.Equal("RESC-TESTE", endedEmployment.TerminationReference);
        Assert.Contains("Último dia do vínculo em 30/06/2027",
            WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(filteredLocation)));
        using var portalAbsence = await portal.GetAsync(absencePath);
        Assert.Contains(portalAbsence.StatusCode,
            new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });

        using var wrongRequest = await IndicateReceipt(second);
        Assert.Equal(HttpStatusCode.OK, wrongRequest.StatusCode);
        Assert.Contains("documento vinculado a esta solicitação",
            WebUtility.HtmlDecode(await wrongRequest.Content.ReadAsStringAsync()));
        using var indicatedReceipt = await IndicateReceipt(first);
        Assert.Equal(HttpStatusCode.Redirect, indicatedReceipt.StatusCode);
        using var repeatedReceipt = await IndicateReceipt(first);
        Assert.Equal(HttpStatusCode.Redirect, repeatedReceipt.StatusCode);

        var tracked = await db.Set<PayrollEmployment>().AsNoTracking().SingleAsync(link => link.RequestId == first);
        Assert.Equal(ExternalAdmissionStatus.Accepted, tracked.ExternalStatus);
        Assert.Equal(4, tracked.ExternalVersion);
        Assert.Equal("LOTE-002", tracked.ExternalReference);
        Assert.Equal(receiptVersionId, tracked.ReceiptVersionId);
        Assert.Equal(1, await db.ServiceRequestActivities.CountAsync(activity =>
            activity.Type == ServiceRequestActivityType.AdmissionReceipt && activity.RelatedDocumentId == receiptDocumentId));
        Assert.Equal(4, await db.ServiceRequestActivities.CountAsync(activity =>
            activity.Type == ServiceRequestActivityType.ExternalProcessing && activity.ActorId == scenario.MemberId));
        var updatedOffice = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(office));
        Assert.Contains("Retorno aceito", updatedOffice);
        Assert.Contains("Retorno rejeitado — Pendência de cadastro", updatedOffice);
        Assert.DoesNotContain("RETORNO-ANTIGO", updatedOffice);
        Assert.Contains("Vínculo previsto registrado", updatedOffice);
        Assert.Contains($"versionId={receiptVersionId}", updatedOffice);
        Assert.Contains("Versão indicada entregue ao cliente", updatedOffice);
        var alreadyDelivered = await scenario.Colleague.GetStringAsync(pendingDeliveriesPath);
        Assert.DoesNotContain($"id=\"request-{first}\"", alreadyDelivered);
        var payrollDeliveredInPortal = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(payrollPath));
        Assert.Contains("Comprovante entregue", payrollDeliveredInPortal);
        Assert.Contains("Entregas pendentes (0)", payrollDeliveredInPortal);
        var documentsPath = $"/clients/{scenario.ClientId}/documents";
        Assert.Contains($"href=\"{documentsPath}#document-{receiptDocumentId}\"", updatedOffice);
        using var downloaded = await scenario.Colleague.GetAsync(
            $"{documentsPath}?handler=Download&documentId={receiptDocumentId}&versionId={receiptVersionId}");
        Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
        Assert.Equal("application/pdf", downloaded.Content.Headers.ContentType?.MediaType);
        Assert.Equal(receiptBytes, await downloaded.Content.ReadAsByteArrayAsync());
        var updatedPortal = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/requests"));
        Assert.DoesNotContain("LOTE-002", updatedPortal);
        Assert.DoesNotContain("Vínculo previsto registrado", updatedPortal);
        Assert.DoesNotContain("Versão 1 indicada como comprovante do retorno.", updatedPortal);

        var indicatedAt = await db.ServiceRequestActivities.Where(activity =>
                activity.RequestId == first && activity.Type == ServiceRequestActivityType.AdmissionReceipt)
            .Select(activity => activity.OccurredAt).SingleAsync();
        Task<HttpResponseMessage> RecordHandoff(
            Guid versionId, string recipient, string channel = "Email", bool filterPending = false) =>
            scenario.Colleague.PostAsync($"{(filterPending ? pendingDeliveriesPath : office)}&handler=RecordAdmissionReceiptDelivery",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["requestId"] = first.ToString(),
                    ["versionId"] = versionId.ToString(),
                    ["recipient"] = recipient,
                    ["deliveredOn"] = indicatedAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    ["deliveryChannel"] = channel,
                    ["deliveryReference"] = "Protocolo interno fictício 013",
                    ["__RequestVerificationToken"] = token,
                }));
        const string handoffRecipient = "Destinatária fictícia do comprovante";
        using var invalidHandoff = await RecordHandoff(receiptVersionId, handoffRecipient, "Phone");
        Assert.Equal(HttpStatusCode.OK, invalidHandoff.StatusCode);
        Assert.Contains("presencialmente, por mensagem ou por e-mail",
            WebUtility.HtmlDecode(await invalidHandoff.Content.ReadAsStringAsync()));
        using var handoff = await RecordHandoff(receiptVersionId, handoffRecipient);
        Assert.Equal(HttpStatusCode.Redirect, handoff.StatusCode);
        using var repeatedHandoff = await RecordHandoff(receiptVersionId, handoffRecipient);
        Assert.Equal(HttpStatusCode.Redirect, repeatedHandoff.StatusCode);
        using var conflictingHandoff = await RecordHandoff(receiptVersionId, "Outro destinatário fictício");
        Assert.Equal(HttpStatusCode.OK, conflictingHandoff.StatusCode);
        var handoffActivity = await db.ServiceRequestActivities.AsNoTracking().SingleAsync(activity =>
            activity.RequestId == first && activity.Type == ServiceRequestActivityType.ReceiptHandedOff);
        Assert.Equal(receiptVersionId, handoffActivity.RelatedDocumentVersionId);
        Assert.Equal(scenario.MemberId, handoffActivity.ActorId);
        Assert.Contains(handoffRecipient, handoffActivity.Message);
        Assert.Contains("Entrega desta versão fora do portal registrada",
            WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(office)));
        Assert.DoesNotContain(handoffRecipient, WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/requests")));

        var documentsToken = ExtractAntiforgeryToken(await scenario.Colleague.GetStringAsync(documentsPath));
        using var revision = new MultipartFormDataContent();
        revision.Add(new StringContent(receiptDocumentId.ToString()), "documentId");
        revision.Add(new StringContent(documentsToken), "__RequestVerificationToken");
        var revisedPdf = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("%PDF-1.7\nRetorno revisado fictício\n%%EOF"));
        revisedPdf.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        revision.Add(revisedPdf, "file", "retorno-revisado.pdf");
        using var versionResponse = await scenario.Colleague.PostAsync($"{documentsPath}?handler=Version", revision);
        Assert.Equal(HttpStatusCode.Redirect, versionResponse.StatusCode);
        var nextVersion = await db.ClientDocumentVersions.Where(version => version.DocumentId == receiptDocumentId
            && version.Number == 2).Select(version => version.Id).SingleAsync();
        Assert.Contains("Versão indicada entregue ao cliente",
            WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(office)));

        using var replaced = await IndicateReceipt(first, nextVersion, receiptVersionId);
        Assert.Equal(HttpStatusCode.Redirect, replaced.StatusCode);
        var replacementPage = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(office));
        Assert.Contains("Versão indicada a conferir", replacementPage);
        Assert.DoesNotContain("Entrega desta versão fora do portal registrada", replacementPage);
        using var staleHandoff = await RecordHandoff(receiptVersionId, handoffRecipient);
        Assert.Equal(HttpStatusCode.OK, staleHandoff.StatusCode);
        Assert.Contains("O comprovante indicado mudou",
            WebUtility.HtmlDecode(await staleHandoff.Content.ReadAsStringAsync()));

        Task<HttpResponseMessage> DocumentAction(string handler) =>
            scenario.Colleague.PostAsync($"{documentsPath}?handler={handler}",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["documentId"] = receiptDocumentId.ToString(),
                    ["__RequestVerificationToken"] = documentsToken,
                }));
        using var reviewed = await DocumentAction("CompleteReview");
        Assert.Equal(HttpStatusCode.Redirect, reviewed.StatusCode);
        var pendingReview = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(pendingDeliveriesPath));
        Assert.Contains($"id=\"request-{first}\"", pendingReview);
        Assert.Contains("Versão indicada pronta para entrega", pendingReview);
        Assert.Contains("entregaPendente=true", pendingReview, StringComparison.OrdinalIgnoreCase);
        var payrollAwaitingDelivery = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(payrollPath));
        Assert.Contains("Comprovante pendente de entrega", payrollAwaitingDelivery);
        Assert.Contains("Entregas pendentes (1)", payrollAwaitingDelivery);

        using var handoffFromFilter = await RecordHandoff(nextVersion, handoffRecipient, filterPending: true);
        Assert.Equal(HttpStatusCode.Redirect, handoffFromFilter.StatusCode);
        Assert.Equal($"{office}#request-{first}", handoffFromFilter.Headers.Location?.OriginalString);
        var deliveryNotice = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(office));
        Assert.Contains($"id=\"request-notice-{first}\">Entrega fora do portal registrada.", deliveryNotice);
        var afterHandoff = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(pendingDeliveriesPath));
        Assert.DoesNotContain($"id=\"request-{first}\"", afterHandoff);
        Assert.Contains("Nenhum comprovante de admissão pendente de entrega", afterHandoff);
        var payrollDeliveredOutsidePortal = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(payrollPath));
        Assert.Contains("Comprovante entregue", payrollDeliveredOutsidePortal);
        Assert.Contains("Entregas pendentes (0)", payrollDeliveredOutsidePortal);
        var filteredAfterHandoff = WebUtility.HtmlDecode(
            await scenario.Colleague.GetStringAsync(filteredPayrollPath));
        Assert.DoesNotContain($"id=\"payroll-employment-{first}\"", filteredAfterHandoff);
        Assert.Contains("Nenhum vínculo corresponde aos filtros selecionados.", filteredAfterHandoff);

        using var delivered = await DocumentAction("Deliver");
        Assert.Equal(HttpStatusCode.Redirect, delivered.StatusCode);
        Assert.Contains("Versão indicada entregue ao cliente",
            WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(office)));

        using var olderReceipt = await IndicateReceipt(first, receiptVersionId, nextVersion);
        Assert.Equal(HttpStatusCode.Redirect, olderReceipt.StatusCode);
        Assert.Contains("A versão indicada difere da versão mais recente",
            WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(office)));
    }

    [Fact]
    public async Task Admission_kind_migration_preserves_existing_requests_and_protects_classification()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var migrator = db.GetService<IMigrator>();
        const string previous = "AddFiscalRoutineSlas";
        var original = await db.ServiceRequests.AsNoTracking().SingleAsync(row => row.Id == scenario.RequestId);

        await migrator.MigrateAsync(previous);
        await migrator.MigrateAsync();
        var upgraded = await db.ServiceRequests.AsNoTracking().Include(row => row.Activities)
            .SingleAsync(row => row.Id == original.Id);
        Assert.Null(upgraded.Kind);
        Assert.Equal(AdmissionChecklistItem.None, upgraded.AdmissionReviewedItems);
        Assert.Null(upgraded.AdmissionExpectedStartDate);
        Assert.Equal(original.Title, upgraded.Title);
        Assert.Equal(original.Description, upgraded.Description);
        Assert.Equal(original.Type, upgraded.Type);
        Assert.Contains(upgraded.Activities, item => item.Type == ServiceRequestActivityType.Opened);

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE service_requests SET "Kind" = 'PayrollAdmission' WHERE "Id" = {original.Id}""");
        var legacyPage = WebUtility.HtmlDecode(await scenario.Colleague.GetStringAsync(
            $"/clients/{scenario.ClientId}/requests?admissoes=true"));
        Assert.Contains(original.Description, legacyPage);
        Assert.DoesNotContain("aria-label=\"Dados informados na admissão\"", legacyPage);
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous));
        Assert.Contains("Preserve a classificação", refusal.MessageText);
        await migrator.MigrateAsync();
        var retained = await db.ServiceRequests.AsNoTracking().SingleAsync(row => row.Id == original.Id);
        Assert.Equal(ServiceRequestKind.PayrollAdmission, retained.Kind);
    }
}

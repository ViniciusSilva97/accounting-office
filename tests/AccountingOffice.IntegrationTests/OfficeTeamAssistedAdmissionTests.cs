using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Portal_profiles_apply_all_settings_and_keep_individual_options_available()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        const string path = "/team/portal-requests";
        var token = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(path));
        await using (var scope = scenario.Factory.Services.CreateAsyncScope())
        {
            var settings = scope.ServiceProvider.GetRequiredService<IOfficePortalRequestSettings>();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                settings.ApplyProfileAsync(scenario.MemberId, OfficePortalProfile.Internal, "111111", CancellationToken.None));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
                settings.ReadRecentHistoryAsync(scenario.MemberId, CancellationToken.None));
        }

        async Task<string> PreviewAsync(OfficePortalProfile profile)
        {
            using var result = await scenario.Admin.PostAsync(path + "?handler=PreviewProfile",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["Profile"] = profile.ToString(),
                    ["__RequestVerificationToken"] = token,
                }));
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            return WebUtility.HtmlDecode(await result.Content.ReadAsStringAsync());
        }

        Task<HttpResponseMessage> ConfirmAsync(OfficePortalProfile profile, string revision) =>
            scenario.Admin.PostAsync(path + "?handler=Profile", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Profile"] = profile.ToString(),
                    ["ExpectedSettings"] = revision,
                    ["__RequestVerificationToken"] = token,
                }));

        async Task ApplyAsync(OfficePortalProfile profile)
        {
            var before = await ReadAsync();
            var preview = await PreviewAsync(profile);
            Assert.Contains("Após aplicar", preview);
            Assert.Contains($"name=\"ExpectedSettings\" value=\"{before.GetRevision()}\"", preview);
            Assert.Equal(before, await ReadAsync());
            using var result = await ConfirmAsync(profile, before.GetRevision());
            Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        }

        async Task<OfficePortalSettingsSnapshot> ReadAsync()
        {
            await using var scope = scenario.Factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IOfficePortalRequestSettings>()
                .ReadAsync(scenario.AdminId, CancellationToken.None);
        }

        var documentsOnly = new OfficePortalSettingsSnapshot(false, false, true, false, false, false);
        await ApplyAsync(OfficePortalProfile.DocumentConsultation);
        Assert.Equal(documentsOnly, await ReadAsync());
        var documentHome = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal"));
        Assert.Contains("Consultar documentos", documentHome);
        Assert.Contains("href=\"/portal/documents\"", documentHome);
        Assert.DoesNotContain("Enviar arquivo", documentHome);
        Assert.DoesNotContain("href=\"/portal/requests\"", documentHome);
        Assert.DoesNotContain("aria-label=\"Atendimento\"", documentHome);
        Assert.DoesNotContain("id=\"portal-account-title\"", documentHome);
        var sameProfile = await PreviewAsync(OfficePortalProfile.DocumentConsultation);
        Assert.Contains("A configuração atual já corresponde a esse perfil.", sameProfile);
        Assert.DoesNotContain("name=\"ExpectedSettings\"", sameProfile);
        using var repeated = await ConfirmAsync(OfficePortalProfile.DocumentConsultation, documentsOnly.GetRevision());
        Assert.Equal(HttpStatusCode.Redirect, repeated.StatusCode);
        await ApplyAsync(OfficePortalProfile.Internal);
        Assert.Equal(new OfficePortalSettingsSnapshot(false, false, false, false, false, false), await ReadAsync());
        var internalHome = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal"));
        Assert.Contains("id=\"portal-account-title\"", internalHome);
        Assert.Contains("Gerenciar segurança", internalHome);
        Assert.DoesNotContain("href=\"/portal/documents\"", internalHome);
        Assert.DoesNotContain("portal-dashboard-grid", internalHome);
        Assert.DoesNotContain("aria-label=\"Atendimento\"", internalHome);
        await ApplyAsync(OfficePortalProfile.Online);
        var online = new OfficePortalSettingsSnapshot(true, true, true, true, true, true);
        Assert.Equal(online, await ReadAsync());
        var onlineHome = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal"));
        Assert.Contains("Nova solicitação", onlineHome);
        Assert.Contains("Enviar arquivo", onlineHome);
        Assert.Contains("Ver reuniões", onlineHome);
        Assert.Contains("Abrir conversas", onlineHome);
        Assert.DoesNotContain("id=\"portal-account-title\"", onlineHome);
        var stalePreview = await PreviewAsync(OfficePortalProfile.Internal);
        Assert.Contains($"name=\"ExpectedSettings\" value=\"{online.GetRevision()}\"", stalePreview);

        using var customized = await scenario.Admin.PostAsync(path + "?handler=FileUpload",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["FileUploadEnabled"] = "false",
                ["__RequestVerificationToken"] = token,
            }));
        Assert.Equal(HttpStatusCode.Redirect, customized.StatusCode);
        var custom = online with { FileUploadEnabled = false };
        Assert.Equal(custom, await ReadAsync());
        using var stale = await ConfirmAsync(OfficePortalProfile.Internal, online.GetRevision());
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        var stalePage = WebUtility.HtmlDecode(await stale.Content.ReadAsStringAsync());
        Assert.Contains("A configuração mudou desde a prévia", stalePage);
        Assert.Contains("Perfil atual <strong>Personalizado</strong>", stalePage);
        Assert.Equal(custom, await ReadAsync());
        await using var auditScope = scenario.Factory.Services.CreateAsyncScope();
        var db = auditScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(3, await db.AuditEvents.CountAsync(item =>
            item.ActorId == scenario.AdminId && item.Action == "office.portal_profile.applied"));
        var history = await auditScope.ServiceProvider.GetRequiredService<IOfficePortalRequestSettings>()
            .ReadRecentHistoryAsync(scenario.AdminId, CancellationToken.None);
        Assert.Equal(4, history.Entries.Count);
        Assert.Contains(history.Entries, entry => entry.Profile == OfficePortalProfile.DocumentConsultation);
        var uploadChange = Assert.Single(history.Entries, entry => entry.Setting == "Envio de arquivos");
        Assert.Equal(true, uploadChange.Previous);
        Assert.Equal(false, uploadChange.Enabled);
        var name = await db.TeamMembers.Where(member => member.Id == scenario.AdminId)
            .Select(member => member.FullName).SingleAsync();
        Assert.All(history.Entries, entry => Assert.Equal(name, entry.ActorName));
        var historyPage = WebUtility.HtmlDecode(await scenario.Admin.GetStringAsync(path));
        Assert.Contains("Histórico de configurações", historyPage);
        Assert.Contains("Perfil aplicado", historyPage);
        Assert.Contains("Ativada <span aria-label=\"para\">→</span> Desativada", historyPage);
        Assert.Contains(name, historyPage);

        await ApplyAsync(OfficePortalProfile.Internal);
        var latestHistory = await auditScope.ServiceProvider.GetRequiredService<IOfficePortalRequestSettings>()
            .ReadRecentHistoryAsync(scenario.AdminId, CancellationToken.None);
        var oldEvents = history.Entries.Select(entry => entry.Id).ToHashSet();
        var source = Assert.Single(latestHistory.Entries, entry => !oldEvents.Contains(entry.Id));
        Assert.True(source.CanRestore);

        using var restorePreview = await scenario.Admin.PostAsync(path + "?handler=PreviewRestore",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["RestoreEventId"] = source.Id.ToString(),
                ["__RequestVerificationToken"] = token,
            }));
        Assert.Equal(HttpStatusCode.OK, restorePreview.StatusCode);
        var previewPage = WebUtility.HtmlDecode(await restorePreview.Content.ReadAsStringAsync());
        Assert.Contains("Prévia da restauração", previewPage);
        Assert.Contains("Restaurar configuração anterior", previewPage);
        var internalSettings = new OfficePortalSettingsSnapshot(false, false, false, false, false, false);
        Assert.Equal(internalSettings, await ReadAsync());
        using var restored = await scenario.Admin.PostAsync(path + "?handler=Restore",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["RestoreEventId"] = source.Id.ToString(),
                ["ExpectedSettings"] = internalSettings.GetRevision(),
                ["__RequestVerificationToken"] = token,
            }));
        Assert.Equal(HttpStatusCode.Redirect, restored.StatusCode);
        Assert.Equal(custom, await ReadAsync());
        Assert.Equal(1, await db.AuditEvents.CountAsync(item =>
            item.ActorId == scenario.AdminId && item.Action == "office.portal_settings.restored"));
    }

    [Fact]
    public async Task Office_controls_portal_uploads_and_document_visibility_independently()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        const string documentsPath = "/portal/documents";
        const string requestsPath = "/portal/requests";
        const string settingsPath = "/team/portal-requests";
        var documentsToken = ExtractAntiforgeryToken(await portal.GetStringAsync(documentsPath));
        var requestsToken = ExtractAntiforgeryToken(await portal.GetStringAsync(requestsPath));
        const string title = "Documento fictício anterior à pausa";
        const string content = "%PDF-1.7\nDocumento fictício\n%%EOF";

        MultipartFormDataContent DocumentForm(string name)
        {
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(name), "Input.Title");
            form.Add(new StringContent("Payroll"), "Input.Category");
            form.Add(new StringContent(documentsToken), "__RequestVerificationToken");
            var file = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(content));
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(file, "Input.File", "documento.pdf");
            return form;
        }

        async Task SetPortalFileOptionAsync(string handler, string field, bool enabled)
        {
            var token = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(settingsPath));
            using var response = await scenario.Admin.PostAsync($"{settingsPath}?handler={handler}", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    [field] = enabled ? "true" : "false",
                    ["__RequestVerificationToken"] = token,
                }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        using var initialForm = DocumentForm(title);
        using var initialUpload = await portal.PostAsync(documentsPath, initialForm);
        Assert.Equal(HttpStatusCode.Redirect, initialUpload.StatusCode);
        await SetPortalFileOptionAsync("FileUpload", "FileUploadEnabled", false);

        var documents = WebUtility.HtmlDecode(await portal.GetStringAsync(documentsPath));
        Assert.Contains(title, documents);
        Assert.DoesNotContain("id=\"enviar-arquivo\"", documents);
        using var blockedForm = DocumentForm("Documento a bloquear");
        using var blockedUpload = await portal.PostAsync(documentsPath, blockedForm);
        Assert.Equal(HttpStatusCode.Forbidden, blockedUpload.StatusCode);
        using var batchForm = new MultipartFormDataContent();
        batchForm.Add(new StringContent(documentsToken), "__RequestVerificationToken");
        batchForm.Add(new StringContent("descricao,valor\nFictício,1.00"), "BatchFiles", "exemplo.csv");
        using var blockedBatch = await portal.PostAsync(documentsPath + "?handler=BatchUpload", batchForm);
        Assert.Equal(HttpStatusCode.Forbidden, blockedBatch.StatusCode);

        using var createdRequest = await portal.PostAsync(requestsPath, new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Input.Title"] = "Pedido durante a pausa",
                ["Input.Description"] = "A abertura de solicitações continua disponível.",
                ["__RequestVerificationToken"] = requestsToken,
            }));
        Assert.Equal(HttpStatusCode.Redirect, createdRequest.StatusCode);
        Assert.DoesNotContain("Anexar comprovante", WebUtility.HtmlDecode(await portal.GetStringAsync(requestsPath)));
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var requestId = await db.ServiceRequests.Where(item => item.ClientId == scenario.ClientId)
            .Select(item => item.Id).SingleAsync();
        using var attachmentForm = new MultipartFormDataContent();
        attachmentForm.Add(new StringContent(requestsToken), "__RequestVerificationToken");
        attachmentForm.Add(new StringContent(requestId.ToString()), "requestId");
        attachmentForm.Add(new StringContent("Anexo a bloquear"), "attachmentTitle");
        attachmentForm.Add(new StringContent(content), "attachmentFile", "anexo.pdf");
        using var blockedAttachment = await portal.PostAsync(requestsPath + "?handler=Attach", attachmentForm);
        Assert.Equal(HttpStatusCode.Forbidden, blockedAttachment.StatusCode);
        var documentId = await db.ClientDocuments.Where(item => item.ClientId == scenario.ClientId)
            .Select(item => item.Id).SingleAsync();
        var versionId = await db.ClientDocumentVersions.Where(item => item.DocumentId == documentId)
            .Select(item => item.Id).SingleAsync();
        var downloadPath = $"{documentsPath}?handler=Download&documentId={documentId}&versionId={versionId}";
        using var download = await portal.GetAsync(downloadPath);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal(content, await download.Content.ReadAsStringAsync());

        var linkFields = new Dictionary<string, string>
        {
            ["requestId"] = requestId.ToString(),
            ["documentId"] = documentId.ToString(),
            ["__RequestVerificationToken"] = requestsToken,
        };
        using var linked = await portal.PostAsync(requestsPath + "?handler=LinkDocument", new FormUrlEncodedContent(linkFields));
        Assert.Equal(HttpStatusCode.Redirect, linked.StatusCode);
        Assert.Contains(documentId.ToString(), await portal.GetStringAsync("/api/v1/portal/requests"));

        await SetPortalFileOptionAsync("Documents", "DocumentsEnabled", false);
        var hiddenPage = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal"));
        Assert.DoesNotContain("Documentos recentes", hiddenPage);
        Assert.DoesNotContain($"href=\"{documentsPath}\"", hiddenPage);
        Assert.DoesNotContain(title, hiddenPage);
        var requestsWithHiddenFiles = WebUtility.HtmlDecode(await portal.GetStringAsync(requestsPath));
        Assert.Contains("Pedido durante a pausa", requestsWithHiddenFiles);
        Assert.DoesNotContain("Arquivos desta solicitação", requestsWithHiddenFiles);
        Assert.DoesNotContain(documentId.ToString(), await portal.GetStringAsync("/api/v1/portal/dashboard"));
        Assert.DoesNotContain(documentId.ToString(), await portal.GetStringAsync("/api/v1/portal/requests"));
        using var comment = await portal.PostAsJsonAsync($"/api/v1/portal/requests/{requestId}/comments",
            new { Message = "Pedido em acompanhamento." });
        Assert.Equal(HttpStatusCode.OK, comment.StatusCode);
        Assert.DoesNotContain(documentId.ToString(), await comment.Content.ReadAsStringAsync());

        foreach (var blockedPath in new[]
                 {
                     documentsPath, downloadPath, "/api/v1/portal/documents", $"{documentsPath}/{documentId}/preview",
                     $"{documentsPath}?handler=BusinessFileDownload&fileId={documentId}",
                 })
        {
            using var blocked = await portal.GetAsync(blockedPath);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        }

        using var unlinkBlocked = await portal.DeleteAsync($"/api/v1/portal/requests/{requestId}/documents/{documentId}");
        Assert.Equal(HttpStatusCode.Forbidden, unlinkBlocked.StatusCode);
        var officeDocuments = await scenario.Admin.GetStringAsync($"/clients/{scenario.ClientId}/documents");
        Assert.Contains(title, WebUtility.HtmlDecode(officeDocuments));

        await SetPortalFileOptionAsync("Documents", "DocumentsEnabled", true);
        Assert.Contains(documentId.ToString(), await portal.GetStringAsync("/api/v1/portal/requests"));
        var restored = WebUtility.HtmlDecode(await portal.GetStringAsync(documentsPath));
        Assert.Contains(title, restored);
        Assert.DoesNotContain("id=\"enviar-arquivo\"", restored);
        await SetPortalFileOptionAsync("FileUpload", "FileUploadEnabled", true);
        using var reopenedForm = DocumentForm("Documento depois da reativação");
        using var reopened = await portal.PostAsync(documentsPath, reopenedForm);
        Assert.Equal(HttpStatusCode.Redirect, reopened.StatusCode);
        Assert.Equal(2, await db.AuditEvents.CountAsync(item =>
            item.ActorId == scenario.AdminId && item.Action == "office.portal_file_upload.settings_updated"));
        Assert.Equal(2, await db.AuditEvents.CountAsync(item =>
            item.ActorId == scenario.AdminId && item.Action == "office.portal_documents.settings_updated"));
    }

    [Fact]
    public async Task Office_can_pause_new_portal_requests_and_reopen_them_without_losing_history()
    {
        await using var scenario = await OfficeScenario.CreateAsync();
        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        await using var scope = scenario.Factory.Services.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<IOfficePortalRequestSettings>();
        await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
            settings.SetOpeningAsync(scenario.MemberId, false, CancellationToken.None));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() =>
            settings.SetRequestsAsync(scenario.MemberId, false, CancellationToken.None));
        const string portalPath = "/portal/requests";
        const string portalAdmissionPath = "/portal/requests/admission";
        const string settingsPath = "/team/portal-requests";
        var requestPage = await portal.GetStringAsync(portalPath);
        var requestForm = new Dictionary<string, string>
        {
            ["Input.Title"] = "Pedido anterior",
            ["Input.Description"] = "Histórico preservado na troca de configuração.",
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(requestPage),
        };
        using var previous = await portal.PostAsync(portalPath, new FormUrlEncodedContent(requestForm));
        Assert.Equal(HttpStatusCode.Redirect, previous.StatusCode);
        var admissionForm = new Dictionary<string, string>
        {
            ["WorkerName"] = "Pessoa fictícia",
            ["JobTitle"] = "Auxiliar",
            ["StartDate"] = "2026-12-15",
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(await portal.GetStringAsync(portalAdmissionPath)),
        };
        async Task SetOpeningAsync(bool enabled)
        {
            var token = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(settingsPath));
            using var response = await scenario.Admin.PostAsync(settingsPath, new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["OpeningEnabled"] = enabled ? "true" : "false",
                    ["__RequestVerificationToken"] = token,
                }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        await SetOpeningAsync(false);
        var disabledPage = await portal.GetStringAsync(portalPath);
        Assert.Contains("Pedido anterior", disabledPage);
        Assert.DoesNotContain("id=\"nova-solicitacao\"", disabledPage);
        Assert.DoesNotContain(portalAdmissionPath, disabledPage);
        using var admissionGet = await portal.GetAsync(portalAdmissionPath);
        Assert.Equal(HttpStatusCode.Forbidden, admissionGet.StatusCode);
        using var blockedAdmission = await portal.PostAsync(portalAdmissionPath, new FormUrlEncodedContent(admissionForm));
        Assert.Equal(HttpStatusCode.Forbidden, blockedAdmission.StatusCode);
        requestForm["Input.Title"] = "Pedido a bloquear";
        using var blockedGeneral = await portal.PostAsync(portalPath, new FormUrlEncodedContent(requestForm));
        Assert.Equal(HttpStatusCode.Forbidden, blockedGeneral.StatusCode);
        using var blockedApi = await portal.PostAsJsonAsync("/api/v1/portal/requests", new
        {
            Type = ServiceRequestType.General,
            Priority = ServiceRequestPriority.Normal,
            Title = "Pedido a bloquear pela API",
            Description = "A configuração vale para a API.",
        });
        Assert.Equal(HttpStatusCode.Forbidden, blockedApi.StatusCode);
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(1, await db.ServiceRequests.CountAsync(request => request.ClientId == scenario.ClientId));

        var officePath = $"/clients/{scenario.ClientId}/requests/admission";
        admissionForm["__RequestVerificationToken"] = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(officePath));
        admissionForm["Channel"] = "Phone";
        using var byOffice = await scenario.Admin.PostAsync(officePath, new FormUrlEncodedContent(admissionForm));
        Assert.Equal(HttpStatusCode.Redirect, byOffice.StatusCode);

        async Task SetRequestVisibilityAsync(bool enabled)
        {
            var token = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(settingsPath));
            using var response = await scenario.Admin.PostAsync(settingsPath + "?handler=Requests",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["RequestsEnabled"] = enabled ? "true" : "false",
                    ["__RequestVerificationToken"] = token,
                }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        var previousId = await db.ServiceRequests.Where(item =>
                item.ClientId == scenario.ClientId && item.Title == "Pedido anterior")
            .Select(item => item.Id).SingleAsync();
        await SetRequestVisibilityAsync(false);
        var home = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal"));
        Assert.DoesNotContain("Pedido anterior", home);
        Assert.DoesNotContain($"href=\"{portalPath}\"", home);
        Assert.DoesNotContain(previousId.ToString(), await portal.GetStringAsync("/api/v1/portal/dashboard"));
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(portalPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync("/api/v1/portal/requests")).StatusCode);
        using var blockedComment = await portal.PostAsJsonAsync($"/api/v1/portal/requests/{previousId}/comments",
            new { Message = "Comentário enviado durante a pausa" });
        Assert.Equal(HttpStatusCode.Forbidden, blockedComment.StatusCode);
        using var blockedWebAction = await portal.PostAsync(portalPath + "?handler=Comment",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["requestId"] = previousId.ToString(),
                ["message"] = "Formulário enviado durante a pausa",
                ["__RequestVerificationToken"] = requestForm["__RequestVerificationToken"],
            }));
        Assert.Equal(HttpStatusCode.Forbidden, blockedWebAction.StatusCode);
        Assert.Contains("Pedido anterior", await scenario.Admin.GetStringAsync($"/clients/{scenario.ClientId}/requests"));
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync("/portal/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync("/portal/support")).StatusCode);

        await SetRequestVisibilityAsync(true);
        var restoredHistory = await portal.GetStringAsync(portalPath);
        Assert.Contains("Pedido anterior", restoredHistory);
        Assert.DoesNotContain("id=\"nova-solicitacao\"", restoredHistory);
        Assert.DoesNotContain("durante a pausa", restoredHistory);

        await SetOpeningAsync(true);
        requestForm["Input.Title"] = "Pedido após reativação";
        using var reopened = await portal.PostAsync(portalPath, new FormUrlEncodedContent(requestForm));
        Assert.Equal(HttpStatusCode.Redirect, reopened.StatusCode);
        Assert.Contains("id=\"nova-solicitacao\"", await portal.GetStringAsync(portalPath));
        Assert.Equal(2, await db.AuditEvents.CountAsync(item =>
            item.ActorId == scenario.AdminId && item.Action == "office.portal_requests.settings_updated"));
        Assert.Equal(2, await db.AuditEvents.CountAsync(item =>
            item.ActorId == scenario.AdminId && item.Action == "office.portal_request_visibility.settings_updated"));
    }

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

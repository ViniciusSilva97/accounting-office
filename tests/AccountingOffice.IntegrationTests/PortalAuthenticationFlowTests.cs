using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Portal;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class PortalAuthenticationFlowTests
{
    [Fact]
    public void Portal_dashboard_translates_request_and_document_states()
    {
        var page = new global::AccountingOffice.Api.Pages.Portal.IndexModel(null!, null!);

        Assert.Equal("Aberta", page.RequestStatusLabel(ServiceRequestStatus.Open));
        Assert.Equal("Em andamento", page.RequestStatusLabel(ServiceRequestStatus.InProgress));
        Assert.Equal(
            "Aguardando sua resposta",
            page.RequestStatusLabel(ServiceRequestStatus.WaitingClient));
        Assert.Equal("Resolvida", page.RequestStatusLabel(ServiceRequestStatus.Resolved));
        Assert.Equal("Cancelada", page.RequestStatusLabel(ServiceRequestStatus.Cancelled));
        Assert.Equal("Recebido", page.DocumentStatusLabel(ClientDocumentStatus.Received));
        Assert.Equal("Em análise", page.DocumentStatusLabel(ClientDocumentStatus.UnderReview));
        Assert.Equal(
            "Análise concluída",
            page.DocumentStatusLabel(ClientDocumentStatus.ReadyForDelivery));
        Assert.Equal("Entregue", page.DocumentStatusLabel(ClientDocumentStatus.Delivered));

        var portalRequests = new global::AccountingOffice.Api.Pages.Portal.RequestsModel(
            null!, null!, null!, null!, null!, null!, null!, null!,
            filesAccess: null!, requestAccess: null!);
        var officeRequests = new global::AccountingOffice.Api.Pages.Clients.RequestsModel(
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        Assert.Equal(
            "Documento vinculado",
            portalRequests.ActivityLabel(ServiceRequestActivityType.DocumentLinked));
        Assert.Equal(
            "Documento desvinculado",
            officeRequests.ActivityLabel(ServiceRequestActivityType.DocumentUnlinked));
        Assert.Equal(
            "Documento de apoio",
            portalRequests.DocumentRoleLabel(ServiceRequestDocumentRole.Supporting));
        Assert.Equal(
            "Documento solicitado",
            officeRequests.DocumentRoleLabel(ServiceRequestDocumentRole.Requested));
        Assert.Equal(
            "Entrega do escritório",
            officeRequests.DocumentRoleLabel(ServiceRequestDocumentRole.Deliverable));
        Assert.Equal(
            "Análise concluída",
            portalRequests.DocumentStatusLabel(ClientDocumentStatus.ReadyForDelivery));

        var portalDocuments = new global::AccountingOffice.Api.Pages.Portal.DocumentsModel(
            null!, null!, null!, null!, null!, null!, null!, null!,
            filesAccess: null!);
        var officeDocuments = new global::AccountingOffice.Api.Pages.Clients.DocumentsModel(
            null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!);
        var officeDashboard = new global::AccountingOffice.Api.Pages.DashboardModel(null!, null!, null!, null!, null!);
        Assert.Equal(
            "Aguardando cliente",
            portalDocuments.RequestStatusLabel(ServiceRequestStatus.WaitingClient));
        Assert.Equal(
            "Analisado",
            portalDocuments.BusinessFileStatusLabel(BusinessFileStatus.Completed));
        Assert.Equal(
            "Recebido sem análise automática",
            portalDocuments.BusinessFileStatusLabel(BusinessFileStatus.Unsupported));
        Assert.Equal(
            "Resolvida",
            officeDocuments.RequestStatusLabel(ServiceRequestStatus.Resolved));
        Assert.Equal(
            "Chave de acesso",
            portalDocuments.FindingLabel("NFE_ACCESS_KEY_IDENTIFIED"));
        Assert.Equal(
            "Verificação estrutural",
            officeDocuments.FindingLabel("NFE_STRUCTURAL_INSPECTION_COMPLETED"));
        Assert.Equal(
            "Leitura segura do arquivo",
            global::AccountingOffice.Api.BusinessFilePresentation.HandlerLabel(
                "BusinessFileSafeReadHandler"));
        Assert.Equal("Na fila", officeDashboard.BusinessFileStatusLabel(BusinessFileStatus.Queued));
        Assert.Equal(
            "Em processamento",
            officeDashboard.BusinessFileStatusLabel(BusinessFileStatus.Processing));
        Assert.Equal(
            "Requer atenção",
            officeDashboard.BusinessFileStatusLabel(BusinessFileStatus.Failed));
        Assert.Equal(
            "Fila operando normalmente",
            officeDashboard.QueueHealthLabel(
                global::AccountingOffice.Application.Notifications.BusinessFileQueueHealth.Normal));
        Assert.Equal(
            "Fila requer revisão",
            officeDashboard.QueueHealthLabel(
                global::AccountingOffice.Application.Notifications.BusinessFileQueueHealth.Attention));
        Assert.Equal(
            "Possível paralisação da fila",
            officeDashboard.QueueHealthLabel(
                global::AccountingOffice.Application.Notifications.BusinessFileQueueHealth.Stalled));
        Assert.Equal(
            "Identificação de formato",
            global::AccountingOffice.Api.BusinessFilePresentation.HandlerLabel(
                "UnsupportedFormatHandler"));
        Assert.Equal(
            "CustomHandler",
            global::AccountingOffice.Api.BusinessFilePresentation.HandlerLabel("CustomHandler"));
    }

    [Fact]
    public async Task Invitation_requires_mfa_and_portal_is_isolated_from_office_routes()
    {
        await using var factory = new AccountingOfficeApiFactory();
        await TestDatabase.ResetAsync(factory.Services);
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true,
            });

        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync(
                "/api/v1/setup",
                new
                {
                    LegalName = "Escritório Exemplo Ltda",
                    TradeName = "Escritório Exemplo",
                    TaxId = "00.000.000/0001-00",
                    OfficeEmail = "contato@example.com",
                    AdminEmail = "admin@example.com",
                    AdminName = "Administrador",
                    AdminPassword = "Admin#2026",
                })).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new
                {
                    Email = "admin@example.com",
                    Password = "Admin#2026",
                    RememberMe = false,
                })).StatusCode);

        var first = await CreateClientAsync(
            client,
            "12.345.678/0001-95",
            "Cliente Permitido Ltda");
        var contactResponse = await client.PostAsJsonAsync(
            $"/api/v1/clients/{first.Id}/contacts",
            new
            {
                FullName = "Maria Cliente",
                Email = "maria.portal@example.com",
                Phone = "31999999999",
                Role = "Owner",
            });
        Assert.Equal(HttpStatusCode.Created, contactResponse.StatusCode);
        var withContact = await contactResponse.Content.ReadFromJsonAsync<ClientSnapshot>(
            JsonOptions);
        var contact = Assert.Single(Assert.IsType<ClientSnapshot>(withContact).Contacts);

        var second = await CreateClientAsync(
            client,
            "98.765.432/0001-99",
            "Cliente Proibido Ltda");
        var secondContactResponse = await client.PostAsJsonAsync($"/api/v1/clients/{second.Id}/contacts",
            new { FullName = "Contato da segunda empresa", Email = "segundo@example.com", Role = "Owner" });
        Assert.Equal(HttpStatusCode.Created, secondContactResponse.StatusCode);
        var secondClient = await secondContactResponse.Content.ReadFromJsonAsync<ClientSnapshot>(JsonOptions);
        var secondContact = Assert.Single(Assert.IsType<ClientSnapshot>(secondClient).Contacts);
        var issue = await client.PostAsync(
            $"/api/v1/clients/{first.Id}/contacts/{contact.Id}/portal-invitations",
            content: null);
        Assert.Equal(HttpStatusCode.Created, issue.StatusCode);
        var invitation = await issue.Content.ReadFromJsonAsync<PortalInvitationResult>(JsonOptions);
        Assert.NotNull(invitation);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.PostAsync("/api/v1/auth/logout", content: null)).StatusCode);

        var activationPage = await client.GetAsync(
            $"/portal/activate?token={WebUtility.UrlEncode(invitation.Token)}");
        Assert.Equal(HttpStatusCode.OK, activationPage.StatusCode);
        var activationHtml = await activationPage.Content.ReadAsStringAsync();
        var activationToken = ExtractAntiforgeryToken(activationHtml);
        var activation = await client.PostAsync(
            "/portal/activate",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = activationToken,
                    ["Token"] = invitation.Token,
                    ["Input.Password"] = "Client#2026",
                    ["Input.ConfirmPassword"] = "Client#2026",
                }));
        Assert.Equal(HttpStatusCode.Redirect, activation.StatusCode);
        Assert.Equal("/portal/setup-mfa", activation.Headers.Location?.OriginalString);

        Assert.Equal(
            HttpStatusCode.Redirect,
            (await client.GetAsync("/portal")).StatusCode);
        var setupPage = await client.GetAsync("/portal/setup-mfa");
        Assert.Equal(HttpStatusCode.OK, setupPage.StatusCode);
        Assert.Contains("no-store", setupPage.Headers.CacheControl?.ToString() ?? string.Empty);
        var setupHtml = await setupPage.Content.ReadAsStringAsync();
        Assert.Contains("data:image/png;base64,", setupHtml);
        var sharedKey = ExtractSharedKey(setupHtml);
        var setup = await client.PostAsync(
            "/portal/setup-mfa",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(setupHtml),
                    ["Input.Code"] = GenerateTotp(sharedKey),
                }));
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var setupResultHtml = await setup.Content.ReadAsStringAsync();
        Assert.Contains("MFA ativado", setupResultHtml);
        Assert.Equal(8, ExtractRecoveryCodes(setupResultHtml).Count);

        var officeSecurity = await client.GetAsync("/account/security");
        Assert.Equal(HttpStatusCode.Redirect, officeSecurity.StatusCode);
        Assert.Contains("/account/access-denied", officeSecurity.Headers.Location?.OriginalString,
            StringComparison.OrdinalIgnoreCase);

        var portal = await client.GetAsync("/portal");
        Assert.Equal(HttpStatusCode.OK, portal.StatusCode);
        var portalHtml = await portal.Content.ReadAsStringAsync();
        Assert.Contains("Cliente Permitido Ltda", portalHtml);
        Assert.DoesNotContain("Cliente Proibido Ltda", portalHtml);
        Assert.Equal(
            HttpStatusCode.OK,
            (await client.GetAsync("/api/v1/portal/client")).StatusCode);

        var requestPage = await client.GetAsync("/portal/requests");
        Assert.Equal(HttpStatusCode.OK, requestPage.StatusCode);
        var requestHtml = await requestPage.Content.ReadAsStringAsync();
        var opened = await client.PostAsync(
            "/portal/requests",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(requestHtml),
                    ["Input.Type"] = "Payroll",
                    ["Input.Priority"] = "Normal",
                    ["Input.Title"] = "Folha de outubro",
                    ["Input.Description"] = "Precisamos processar a folha mensal.",
                }));
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
        Assert.Equal("/portal/requests", opened.Headers.Location?.OriginalString);
        var portalRequests = await client.GetFromJsonAsync<ServiceRequestSnapshot[]>(
            "/api/v1/portal/requests",
            JsonOptions);
        var serviceRequest = Assert.Single(Assert.IsType<ServiceRequestSnapshot[]>(portalRequests));
        Assert.Equal(first.Id, serviceRequest.ClientId);
        Assert.Equal(ServiceRequestStatus.Open, serviceRequest.Status);
        Assert.Single(serviceRequest.Activities);
        var portalDashboard = await client.GetFromJsonAsync<PortalDashboardSnapshot>(
            "/api/v1/portal/dashboard",
            JsonOptions);
        Assert.NotNull(portalDashboard);
        Assert.Equal(1, portalDashboard.ActiveRequests);
        Assert.Equal(serviceRequest.Id, Assert.Single(portalDashboard.Requests).Id);
        var portalComment = await client.PostAsJsonAsync(
            $"/api/v1/portal/requests/{serviceRequest.Id}/comments",
            new { Message = "Enviei as informações para análise." });
        Assert.Equal(HttpStatusCode.OK, portalComment.StatusCode);
        serviceRequest = Assert.IsType<ServiceRequestSnapshot>(
            await portalComment.Content.ReadFromJsonAsync<ServiceRequestSnapshot>(JsonOptions));
        Assert.Equal(2, serviceRequest.Activities.Count);
        Assert.Contains(
            serviceRequest.Activities,
            activity => activity.Type == ServiceRequestActivityType.Commented
                && activity.ActorKind == ServiceRequestActorKind.ClientContact);

        ClientDocumentSnapshot linkedDocument;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var upload = scope.ServiceProvider.GetRequiredService<UploadPortalDocumentHandler>();
            await using var content = new MemoryStream(
                System.Text.Encoding.UTF8.GetBytes("%PDF-1.7 linked document"));
            linkedDocument = await upload.HandleAsync(
                new UploadPortalDocumentCommand(
                    first.Id,
                    contact.Id,
                    "Folha de outubro assinada",
                    ClientDocumentCategory.Payroll,
                    new DateOnly(2026, 10, 1),
                    new ClientDocumentUpload(content, "folha.pdf", "application/pdf")),
                CancellationToken.None);
        }

        var linkResponse = await client.PostAsync(
            $"/api/v1/portal/requests/{serviceRequest.Id}/documents/{linkedDocument.Id}",
            content: null);
        Assert.Equal(HttpStatusCode.OK, linkResponse.StatusCode);
        var linkedRequest = Assert.IsType<ServiceRequestSnapshot>(
            await linkResponse.Content.ReadFromJsonAsync<ServiceRequestSnapshot>(JsonOptions));
        Assert.Equal(linkedDocument.Id, Assert.Single(
            linkedRequest.DocumentLinks,
            link => link.UnlinkedAt is null).DocumentId);

        requestPage = await client.GetAsync("/portal/requests");
        requestHtml = WebUtility.HtmlDecode(await requestPage.Content.ReadAsStringAsync());
        Assert.Contains("Folha de outubro assinada", requestHtml);
        Assert.Contains("Documento vinculado", requestHtml);
        var documentPage = await client.GetAsync("/portal/documents");
        var documentHtml = WebUtility.HtmlDecode(await documentPage.Content.ReadAsStringAsync());
        Assert.Contains("Solicitações relacionadas", documentHtml);
        Assert.Contains("Folha de outubro", documentHtml);

        var unlinkResponse = await client.SendAsync(
            new HttpRequestMessage(
                HttpMethod.Delete,
                $"/api/v1/portal/requests/{serviceRequest.Id}/documents/{linkedDocument.Id}"));
        Assert.Equal(HttpStatusCode.OK, unlinkResponse.StatusCode);

        requestPage = await client.GetAsync("/portal/requests");
        requestHtml = await requestPage.Content.ReadAsStringAsync();
        var linkedByPage = await client.PostAsync(
            "/portal/requests?handler=LinkDocument",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(requestHtml),
                    ["requestId"] = serviceRequest.Id.ToString(),
                    ["documentId"] = linkedDocument.Id.ToString(),
                }));
        Assert.Equal(HttpStatusCode.Redirect, linkedByPage.StatusCode);

        requestPage = await client.GetAsync("/portal/requests");
        requestHtml = await requestPage.Content.ReadAsStringAsync();
        var unlinkedByPage = await client.PostAsync(
            "/portal/requests?handler=UnlinkDocument",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(requestHtml),
                    ["requestId"] = serviceRequest.Id.ToString(),
                    ["documentId"] = linkedDocument.Id.ToString(),
                }));
        Assert.Equal(HttpStatusCode.Redirect, unlinkedByPage.StatusCode);
        Assert.Equal($"/portal/requests#request-files-{serviceRequest.Id}", unlinkedByPage.Headers.Location?.OriginalString);

        requestPage = await client.GetAsync("/portal/requests");
        requestHtml = await requestPage.Content.ReadAsStringAsync();
        Assert.Contains("Documento desvinculado", WebUtility.HtmlDecode(requestHtml));
        async Task<string> PostDocumentFragment(string handler)
        {
            using var action = new HttpRequestMessage(HttpMethod.Post, $"/portal/requests?handler={handler}");
            action.Headers.Add("HX-Request", "true");
            action.Headers.Add("HX-Target", $"request-attachments-{serviceRequest.Id}");
            action.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractAntiforgeryToken(requestHtml),
                ["requestId"] = serviceRequest.Id.ToString(),
                ["documentId"] = linkedDocument.Id.ToString(),
            });
            using var response = await client.SendAsync(action);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal("rendered", Assert.Single(response.Headers.GetValues("X-Request-Attachment")));
            var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.Contains($"id=\"request-attachments-{serviceRequest.Id}\"", html);
            Assert.DoesNotContain("<html", html);
            return html;
        }

        var linkedFragment = await PostDocumentFragment("LinkDocument");
        Assert.Contains("Documento vinculado à solicitação.", linkedFragment);
        Assert.Contains("1 vínculo(s)", linkedFragment);
        var unlinkedFragment = await PostDocumentFragment("UnlinkDocument");
        Assert.Contains("O arquivo continua em Documentos.", unlinkedFragment);
        Assert.Contains("Nenhum documento vinculado.", unlinkedFragment);
        Assert.Contains("<strong>Documento desvinculado</strong>", unlinkedFragment);
        var duplicateUnlink = await PostDocumentFragment("UnlinkDocument");
        Assert.Contains("data-attachment-feedback", duplicateUnlink);
        Assert.Contains("role=\"alert\"", duplicateUnlink);
        Assert.Contains("Nenhum documento vinculado.", duplicateUnlink);
        Assert.Contains("Folha de outubro assinada", WebUtility.HtmlDecode(await client.GetStringAsync("/portal/documents")));

        var officeRoute = await client.GetAsync("/clients");
        Assert.Equal(HttpStatusCode.Redirect, officeRoute.StatusCode);
        Assert.NotNull(officeRoute.Headers.Location);
        Assert.StartsWith(
            "/account/access-denied",
            officeRoute.Headers.Location.PathAndQuery,
            StringComparison.Ordinal);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.GetAsync("/api/v1/clients")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/v1/clients/{first.Id}/requests")).StatusCode);

        var securityPage = await client.GetAsync("/portal/security");
        Assert.Equal(HttpStatusCode.OK, securityPage.StatusCode);
        Assert.Contains(
            "Restam <strong>8</strong> códigos",
            WebUtility.HtmlDecode(await securityPage.Content.ReadAsStringAsync()));
        var securityHtml = await securityPage.Content.ReadAsStringAsync();
        var rejectedRegeneration = await client.PostAsync(
            "/portal/security?handler=Regenerate",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(securityHtml),
                    ["Input.Password"] = "senha-incorreta",
                    ["Input.AuthenticatorCode"] = GenerateTotp(sharedKey),
                }));
        Assert.Equal(HttpStatusCode.OK, rejectedRegeneration.StatusCode);
        var rejectedHtml = await rejectedRegeneration.Content.ReadAsStringAsync();
        Assert.Contains(
            "Senha ou código do autenticador inválido",
            WebUtility.HtmlDecode(rejectedHtml));
        Assert.DoesNotContain("senha-incorreta", rejectedHtml);
        Assert.Empty(ExtractRecoveryCodes(rejectedHtml));

        securityPage = await client.GetAsync("/portal/security");
        securityHtml = await securityPage.Content.ReadAsStringAsync();
        var regenerated = await client.PostAsync(
            "/portal/security?handler=Regenerate",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(securityHtml),
                    ["Input.Password"] = "Client#2026",
                    ["Input.AuthenticatorCode"] = GenerateTotp(sharedKey),
                }));
        Assert.Equal(HttpStatusCode.OK, regenerated.StatusCode);
        var regeneratedHtml = await regenerated.Content.ReadAsStringAsync();
        Assert.Contains(
            "códigos anteriores foram revogados",
            WebUtility.HtmlDecode(regeneratedHtml));
        var recoveryCode = Assert.Single(ExtractRecoveryCodes(regeneratedHtml).Take(1));

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.PostAsync("/api/v1/auth/logout", content: null)).StatusCode);
        var passwordLogin = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new
            {
                Email = "maria.portal@example.com",
                Password = "Client#2026",
                RememberMe = false,
            });
        Assert.Equal(HttpStatusCode.Accepted, passwordLogin.StatusCode);
        Assert.Contains("requiresTwoFactor", await passwordLogin.Content.ReadAsStringAsync());

        var recoveryPage = await client.GetAsync("/account/login-recovery");
        Assert.Equal(HttpStatusCode.OK, recoveryPage.StatusCode);
        Assert.Contains("no-store", recoveryPage.Headers.CacheControl?.ToString() ?? string.Empty);
        var recoveryHtml = await recoveryPage.Content.ReadAsStringAsync();
        var recoveryLogin = await client.PostAsync(
            "/account/login-recovery",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(recoveryHtml),
                    ["Input.Code"] = recoveryCode,
                    ["RememberMe"] = "false",
                }));
        Assert.Equal(HttpStatusCode.Redirect, recoveryLogin.StatusCode);
        Assert.Equal("/portal", recoveryLogin.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/portal")).StatusCode);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.PostAsync("/api/v1/auth/logout", content: null)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new
                {
                    Email = "maria.portal@example.com",
                    Password = "Client#2026",
                    RememberMe = false,
                })).StatusCode);
        recoveryPage = await client.GetAsync("/account/login-recovery");
        recoveryHtml = await recoveryPage.Content.ReadAsStringAsync();
        var reusedRecovery = await client.PostAsync(
            "/account/login-recovery",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(recoveryHtml),
                    ["Input.Code"] = recoveryCode,
                    ["RememberMe"] = "false",
                }));
        Assert.Equal(HttpStatusCode.OK, reusedRecovery.StatusCode);
        Assert.Contains(
            "inválido ou já utilizado",
            WebUtility.HtmlDecode(await reusedRecovery.Content.ReadAsStringAsync()));

        var mfaPage = await client.GetAsync("/account/login-mfa");
        var mfaHtml = await mfaPage.Content.ReadAsStringAsync();
        var mfaLogin = await client.PostAsync(
            "/account/login-mfa",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(mfaHtml),
                    ["Input.Code"] = GenerateTotp(sharedKey),
                    ["RememberMe"] = "false",
                }));
        Assert.Equal(HttpStatusCode.Redirect, mfaLogin.StatusCode);
        Assert.Equal("/portal", mfaLogin.Headers.Location?.OriginalString);

        securityPage = await client.GetAsync("/portal/security");
        securityHtml = await securityPage.Content.ReadAsStringAsync();
        var resetAuthenticator = await client.PostAsync(
            "/portal/security?handler=ResetAuthenticator",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(securityHtml),
                    ["Input.Password"] = "Client#2026",
                    ["Input.AuthenticatorCode"] = GenerateTotp(sharedKey),
                }));
        Assert.Equal(HttpStatusCode.Redirect, resetAuthenticator.StatusCode);
        Assert.Equal("/portal/setup-mfa", resetAuthenticator.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/portal")).StatusCode);
        setupPage = await client.GetAsync("/portal/setup-mfa");
        Assert.Equal(HttpStatusCode.OK, setupPage.StatusCode);
        setupHtml = await setupPage.Content.ReadAsStringAsync();
        var newSharedKey = ExtractSharedKey(setupHtml);
        Assert.NotEqual(sharedKey, newSharedKey);
        setup = await client.PostAsync(
            "/portal/setup-mfa",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(setupHtml),
                    ["Input.Code"] = GenerateTotp(newSharedKey),
                }));
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);

        var reused = await client.GetStringAsync(
            $"/portal/activate?token={WebUtility.UrlEncode(invitation.Token)}");
        Assert.Contains("Solicite um novo convite", reused);
        Assert.DoesNotContain("Continuar para MFA", reused);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.PostAsync("/api/v1/auth/logout", content: null)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new
                {
                    Email = "admin@example.com",
                    Password = "Admin#2026",
                    RememberMe = false,
                })).StatusCode);

        var officeRequests = await client.GetFromJsonAsync<ServiceRequestSnapshot[]>(
            $"/api/v1/clients/{first.Id}/requests",
            JsonOptions);
        Assert.Single(Assert.IsType<ServiceRequestSnapshot[]>(officeRequests));
        var otherClientRequests = await client.GetFromJsonAsync<ServiceRequestSnapshot[]>(
            $"/api/v1/clients/{second.Id}/requests",
            JsonOptions);
        Assert.Empty(Assert.IsType<ServiceRequestSnapshot[]>(otherClientRequests));

        var officeRequestsPage = await client.GetAsync($"/clients/{first.Id}/requests");
        var officeRequestsHtml = await officeRequestsPage.Content.ReadAsStringAsync();
        using var deliveryForm = new MultipartFormDataContent();
        deliveryForm.Add(
            new StringContent(ExtractAntiforgeryToken(officeRequestsHtml)),
            "__RequestVerificationToken");
        deliveryForm.Add(new StringContent(serviceRequest.Id.ToString()), "requestId");
        deliveryForm.Add(new StringContent("Relatório enviado pela solicitação"), "title");
        deliveryForm.Add(new StringContent("Accounting"), "category");
        deliveryForm.Add(new StringContent("2026-10-01"), "competence");
        var deliveryFile = new ByteArrayContent(
            System.Text.Encoding.UTF8.GetBytes("%PDF-1.7 office delivery"));
        deliveryFile.Headers.ContentType =
            System.Net.Http.Headers.MediaTypeHeaderValue.Parse("application/pdf");
        deliveryForm.Add(deliveryFile, "file", "relatorio.pdf");
        var deliveryResponse = await client.PostAsync(
            $"/clients/{first.Id}/requests?handler=UploadDocument",
            deliveryForm);
        Assert.Equal(HttpStatusCode.Redirect, deliveryResponse.StatusCode);
        var officeDocumentsHtml = WebUtility.HtmlDecode(
            await client.GetStringAsync($"/clients/{first.Id}/documents"));
        Assert.Contains("Relatório enviado pela solicitação", officeDocumentsHtml);

        var dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));
        var triaged = await client.PostAsJsonAsync(
            $"/api/v1/clients/{first.Id}/requests/{serviceRequest.Id}/triage",
            new
            {
                Status = "InProgress",
                Priority = "High",
                DueDate = dueDate.ToString("yyyy-MM-dd"),
            });
        Assert.True(
            triaged.StatusCode == HttpStatusCode.OK,
            $"Triagem retornou {triaged.StatusCode}: {await triaged.Content.ReadAsStringAsync()}");
        var triagedRequest = await triaged.Content.ReadFromJsonAsync<ServiceRequestSnapshot>(
            JsonOptions);
        var triagedSnapshot = Assert.IsType<ServiceRequestSnapshot>(triagedRequest);
        Assert.Equal(ServiceRequestStatus.InProgress, triagedSnapshot.Status);
        Assert.Equal(ServiceRequestPriority.High, triagedSnapshot.Priority);
        Assert.Equal(dueDate, triagedSnapshot.DueDate);
        Assert.NotNull(triagedSnapshot.AssignedTo);
        Assert.Contains(
            triagedSnapshot.Activities,
            activity => activity.Type == ServiceRequestActivityType.Triaged);

        var wrongClientComment = await client.PostAsJsonAsync(
            $"/api/v1/clients/{second.Id}/requests/{serviceRequest.Id}/comments",
            new { Message = "Este comentário não pode ser aceito." });
        Assert.Equal(HttpStatusCode.Forbidden, wrongClientComment.StatusCode);

        var officeComment = await client.PostAsJsonAsync(
            $"/api/v1/clients/{first.Id}/requests/{serviceRequest.Id}/comments",
            new { Message = "Conferência concluída pelo escritório." });
        Assert.Equal(HttpStatusCode.OK, officeComment.StatusCode);
        var commentedSnapshot = Assert.IsType<ServiceRequestSnapshot>(
            await officeComment.Content.ReadFromJsonAsync<ServiceRequestSnapshot>(JsonOptions));
        Assert.Contains(
            commentedSnapshot.Activities,
            activity => activity.Type == ServiceRequestActivityType.Commented
                && activity.Message == "Conferência concluída pelo escritório.");

        var approvalRequest = await client.PostAsJsonAsync(
            $"/api/v1/clients/{first.Id}/requests/{serviceRequest.Id}/approval-requests",
            new { Message = "Autoriza o prosseguimento da folha?" });
        Assert.Equal(HttpStatusCode.OK, approvalRequest.StatusCode);
        var pendingSnapshot = Assert.IsType<ServiceRequestSnapshot>(
            await approvalRequest.Content.ReadFromJsonAsync<ServiceRequestSnapshot>(JsonOptions));
        Assert.Equal(ServiceRequestApprovalStatus.Pending, pendingSnapshot.ApprovalStatus);
        Assert.Equal(ServiceRequestStatus.WaitingClient, pendingSnapshot.Status);
        Assert.Contains(
            pendingSnapshot.Activities,
            activity => activity.Type == ServiceRequestActivityType.ApprovalRequested);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await client.PostAsync("/api/v1/auth/logout", content: null)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Accepted,
            (await client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new
                {
                    Email = "maria.portal@example.com",
                    Password = "Client#2026",
                    RememberMe = false,
                })).StatusCode);
        mfaPage = await client.GetAsync("/account/login-mfa");
        mfaHtml = await mfaPage.Content.ReadAsStringAsync();
        mfaLogin = await client.PostAsync(
            "/account/login-mfa",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(mfaHtml),
                    ["Input.Code"] = GenerateTotp(newSharedKey),
                    ["RememberMe"] = "false",
                }));
        Assert.Equal(HttpStatusCode.Redirect, mfaLogin.StatusCode);

        await VerifyForeignApprovalPreservesPendingRequest(factory, second.Id, secondContact.Id, serviceRequest.Id);

        var approvalDecision = await client.PostAsJsonAsync(
            $"/api/v1/portal/requests/{serviceRequest.Id}/approval-decisions",
            new { Approved = true, Message = "Aprovado para prosseguir." });
        Assert.Equal(HttpStatusCode.OK, approvalDecision.StatusCode);
        var approvedSnapshot = Assert.IsType<ServiceRequestSnapshot>(
            await approvalDecision.Content.ReadFromJsonAsync<ServiceRequestSnapshot>(JsonOptions));
        Assert.Equal(ServiceRequestApprovalStatus.Approved, approvedSnapshot.ApprovalStatus);
        Assert.Equal(ServiceRequestStatus.InProgress, approvedSnapshot.Status);
        Assert.Contains(
            approvedSnapshot.Activities,
            activity => activity.Type == ServiceRequestActivityType.Approved
                && activity.Message == "Aprovado para prosseguir.");
    }

    private static async Task VerifyForeignApprovalPreservesPendingRequest(
        AccountingOfficeApiFactory factory, Guid clientId, Guid contactId, Guid requestId)
    {
        await using var read = factory.Services.CreateAsyncScope();
        var db = read.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var activities = await db.ServiceRequestActivities.CountAsync();
        var notifications = await db.InternalNotifications.CountAsync();

        await using (var attempt = factory.Services.CreateAsyncScope())
        {
            var handler = attempt.ServiceProvider.GetRequiredService<DecideServiceRequestApprovalHandler>();
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => handler.HandleAsync(
                new(clientId, contactId, requestId, true, "Conferência fictícia"), default));
        }

        var persisted = await db.ServiceRequests.AsNoTracking().SingleAsync(row => row.Id == requestId);
        Assert.Equal(ServiceRequestApprovalStatus.Pending, persisted.ApprovalStatus);
        Assert.Equal(ServiceRequestStatus.WaitingClient, persisted.Status);
        Assert.Equal(activities, await db.ServiceRequestActivities.CountAsync());
        Assert.Equal(notifications, await db.InternalNotifications.CountAsync());
    }

    private static async Task<ClientSnapshot> CreateClientAsync(
        HttpClient client,
        string taxId,
        string legalName)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/clients",
            new
            {
                ResponsibleId = (Guid?)null,
                EntityType = "Company",
                TaxId = taxId,
                LegalName = legalName,
                TradeName = legalName,
                ServiceScope = "Services",
                Email = "cliente@example.com",
                Phone = "31999999999",
                StartOfService = "2026-10-16",
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return Assert.IsType<ClientSnapshot>(
            await response.Content.ReadFromJsonAsync<ClientSnapshot>(JsonOptions));
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, "O formulário não contém token antiforgery.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static string ExtractSharedKey(string html)
    {
        var match = Regex.Match(
            html,
            "shared-key\"><code>([^<]+)</code>",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, "A página não contém a chave MFA.");
        return WebUtility.HtmlDecode(match.Groups[1].Value).Replace(" ", string.Empty);
    }

    private static IReadOnlyList<string> ExtractRecoveryCodes(string html) =>
        Regex.Matches(
                html,
                "<code>([A-Za-z0-9-]+)</code>",
                RegexOptions.CultureInvariant)
            .Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))
            .Where(code => code.Contains('-', StringComparison.Ordinal))
            .ToArray();

    private static string GenerateTotp(string base32Key)
    {
        var key = DecodeBase32(base32Key);
        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        Span<byte> counterBytes = stackalloc byte[8];
        for (var index = 7; index >= 0; index--)
        {
            counterBytes[index] = (byte)(counter & 0xff);
            counter >>= 8;
        }

        var hash = HMACSHA1.HashData(key, counterBytes);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24)
            | (hash[offset + 1] << 16)
            | (hash[offset + 2] << 8)
            | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    private static byte[] DecodeBase32(string value)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        var buffer = 0;
        var bitsLeft = 0;
        foreach (var character in value.ToUpperInvariant().Where(item => item != '='))
        {
            var digit = alphabet.IndexOf(character);
            Assert.True(digit >= 0, "Chave base32 inválida.");
            buffer = (buffer << 5) | digit;
            bitsLeft += 5;
            if (bitsLeft < 8)
            {
                continue;
            }

            bytes.Add((byte)(buffer >> (bitsLeft - 8)));
            bitsLeft -= 8;
            buffer &= (1 << bitsLeft) - 1;
        }

        return bytes.ToArray();
    }

    private static JsonSerializerOptions JsonOptions
    {
        get
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }
    }

    private sealed class AccountingOfficeApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            TestDatabase.Configure(builder);
            builder.ConfigureAppConfiguration(
                configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Database:ApplyMigrations"] = "false",
                        ["DocumentStorage:RootPath"] = Path.Combine(
                            Path.GetTempPath(),
                            "accounting-office-portal-tests"),
                    }));
        }
    }
}


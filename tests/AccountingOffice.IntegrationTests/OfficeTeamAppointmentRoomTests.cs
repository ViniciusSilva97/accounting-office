using System.Net;
using System.Net.Http.Json;
using System.Text;
using AccountingOffice.Api.Realtime;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Admitted_room_reuses_chat_and_preserves_document_versions_and_client_isolation()
    {
        using var testFiles = new TemporaryDocumentFiles();
        await using var s = await OfficeScenario.CreateAsync(documentStorageRoot: testFiles.Root);
        var room = await AdmittedRoomAsync(s);
        await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Outra conversa fora da sala");
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var path = $"/appointments/{room.Id}/room";
        var dashboard = WebUtility.HtmlDecode(await s.Colleague.GetStringAsync("/dashboard"));
        Assert.Contains("Atendimentos de hoje", dashboard);
        Assert.Contains($"/appointments#appointment-{room.Id}", dashboard);
        Assert.Contains($"id=\"appointment-{room.Id}\"", await s.Colleague.GetStringAsync("/appointments"));
        var files = new List<string>();
        try
        {
            Guid documentId, deliveredId, internalId, hiddenId, otherDocumentId, otherVersionId, foreignDocumentId, foreignVersionId;
            var bytes = Encoding.UTF8.GetBytes("%PDF-1.7\nVersão entregue fictícia\n%%EOF");
            await using (var scope = s.Factory.Services.CreateAsyncScope())
            {
                var services = scope.ServiceProvider;
                var db = services.GetRequiredService<AccountingOfficeDbContext>();
                var storage = services.GetRequiredService<IClientDocumentStorage>();
                var client = await db.Clients.SingleAsync(row => row.Id == s.ClientId);
                var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
                async Task<StoredClientDocumentData> Store(string name)
                {
                    using var content = new MemoryStream(bytes);
                    var saved = await storage.SaveAsync(content, name, "application/pdf", default);
                    files.Add(saved.StorageKey);
                    return saved;
                }
                var document = ClientDocument.Create(client.OfficeId, client.Id, ClientDocumentActorKind.OfficeMember,
                    member.Id, "Documento entregue para a sala", ClientDocumentCategory.Fiscal, null,
                    await Store("entregue-sala.pdf"), room.Start);
                document.Classify(member, document.Title, document.Category, null, room.Start);
                document.CompleteReview(member, room.Start);
                document.DeliverLatest(member, room.Start);
                deliveredId = document.DeliveredVersionId!.Value;
                document.AddOfficeVersion(member, await Store("revisao-interna-sala.pdf"), room.Start);
                documentId = document.Id;
                internalId = document.Versions.Single(row => row.Number == 2).Id;
                var hidden = ClientDocument.Create(client.OfficeId, client.Id, ClientDocumentActorKind.OfficeMember,
                    member.Id, "Documento confidencial ainda interno", ClientDocumentCategory.Fiscal, null,
                    await Store("somente-escritorio-sala.pdf"), room.Start);
                hiddenId = hidden.Id;
                var otherClient = await db.Clients.SingleAsync(row => row.LegalName == "Outra empresa fiscal");
                var other = ClientDocument.Create(client.OfficeId, otherClient.Id, ClientDocumentActorKind.OfficeMember,
                    member.Id, "Documento de outra empresa", ClientDocumentCategory.Fiscal, null,
                    await Store("outra-empresa.pdf"), room.Start);
                otherDocumentId = other.Id; otherVersionId = other.Versions.Single().Id;
                var foreignClient = await db.Clients.SingleAsync(row => row.LegalName == "Cliente externo da fixture");
                var foreignMember = await db.TeamMembers.SingleAsync(row => row.OfficeId == foreignClient.OfficeId);
                var foreign = ClientDocument.Create(foreignClient.OfficeId, foreignClient.Id, ClientDocumentActorKind.OfficeMember,
                    foreignMember.Id, "Documento de outro escritório", ClientDocumentCategory.Fiscal, null,
                    await Store("outro-escritorio.pdf"), room.Start);
                foreignDocumentId = foreign.Id; foreignVersionId = foreign.Versions.Single().Id;
                db.ClientDocuments.AddRange(document, hidden, other, foreign);
                await db.SaveChangesAsync();
            }
            using var anonymous = Browser(s.Factory);
            Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync(path)).StatusCode); // Active admin, not designated.
            var portalResponse = await portal.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, portalResponse.StatusCode);
            Assert.Contains("no-store", portalResponse.Headers.CacheControl!.ToString());
            var portalHtml = WebUtility.HtmlDecode(await portalResponse.Content.ReadAsStringAsync());
            Assert.Contains("Sala integrada fictícia", portalHtml);
            Assert.DoesNotContain("Outra conversa fora da sala", portalHtml);
            Assert.Contains("entregue-sala.pdf", portalHtml);
            Assert.DoesNotContain("revisao-interna-sala.pdf", portalHtml);
            Assert.DoesNotContain("Documento confidencial ainda interno", portalHtml);
            Assert.DoesNotContain(hiddenId.ToString(), portalHtml);
            Assert.DoesNotContain("Documento de outra empresa", portalHtml);
            Assert.DoesNotContain("Documento de outro escritório", portalHtml);
            const string today = "/appointments?periodo=hoje";
            var calendar = WebUtility.HtmlDecode(await s.Colleague.GetStringAsync(today));
            Assert.Contains("Período da agenda", calendar);
            Assert.Contains($"href=\"{path}?periodo=hoje\"", calendar);
            Assert.True(calendar.IndexOf($"id=\"appointment-{room.Id}\"", StringComparison.Ordinal)
                < calendar.IndexOf("Horários da agenda", StringComparison.Ordinal));
            var officeHtml = WebUtility.HtmlDecode(await s.Colleague.GetStringAsync(path + "?periodo=hoje"));
            Assert.Contains($"href=\"{today}\">Voltar à agenda", officeHtml);
            Assert.Contains("revisao-interna-sala.pdf", officeHtml);
            Assert.Contains("Somente escritório", officeHtml);
            Assert.DoesNotContain("Documento de outra empresa", officeHtml);
            Assert.DoesNotContain("Documento de outro escritório", officeHtml);
            Assert.Contains("Entrar na sala", await portal.GetStringAsync("/portal/appointments"));
            Assert.Contains("Entrar na sala", await s.Colleague.GetStringAsync("/appointments"));
            string Download(Guid doc, Guid version) => path + $"?handler=Download&documentId={doc}&versionId={version}";
            Assert.Equal(bytes, await portal.GetByteArrayAsync(Download(documentId, deliveredId)));
            Assert.Equal(bytes, await s.Colleague.GetByteArrayAsync(Download(documentId, internalId)));
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(Download(documentId, internalId))).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await portal.GetAsync(Download(documentId, Guid.NewGuid()))).StatusCode);
            foreach (var browser in new[] { portal, s.Colleague })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync(Download(otherDocumentId, otherVersionId))).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync(Download(foreignDocumentId, foreignVersionId))).StatusCode);
            }
            var token = ExtractAntiforgeryToken(portalHtml);
            var operation = Guid.NewGuid();
            async Task<HttpResponseMessage> Send(HttpClient browser, string csrf, Guid requestId, string message, Guid? conversation = null)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/live/message")
                {
                    Content = JsonContent.Create(new { RequestId = requestId, ClientId = s.ClientId,
                        ConversationId = conversation ?? room.Chat, Message = message, AppointmentId = room.Id }),
                };
                request.Headers.Add("RequestVerificationToken", csrf);
                return await browser.SendAsync(request);
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(portal, "", operation, "Mensagem fictícia da sala")).StatusCode);
            Assert.All(await Task.WhenAll(Send(portal, token, operation, "Mensagem fictícia da sala"),
                Send(portal, token, operation, "Mensagem fictícia da sala")), response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(portal, token, operation, "Texto diferente")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(portal, token, Guid.NewGuid(), "Conversa adulterada", Guid.NewGuid())).StatusCode);
            var officeToken = ExtractAntiforgeryToken(officeHtml);
            Assert.Equal(HttpStatusCode.OK, (await s.Colleague.PostAsync(path + "?handler=Message", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = officeToken, ["message"] = "Sem identificador de envio" }))).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await Send(s.Colleague, officeToken, Guid.NewGuid(), "Resposta fictícia do escritório")).StatusCode);
            Assert.Equal(HttpStatusCode.Redirect, (await s.Colleague.PostAsync(path + "?handler=Message", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = officeToken,
                    ["requestId"] = Guid.NewGuid().ToString(), ["message"] = "Resposta pelo formulário" }))).StatusCode);
            var updated = WebUtility.HtmlDecode(await portal.GetStringAsync(path));
            Assert.Contains("Resposta fictícia do escritório", updated);
            Assert.Contains("Resposta pelo formulário", updated);
            await using (var scope = s.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
                Assert.Equal(1, await db.SupportConversationEntries.CountAsync(row => row.ConversationId == room.Chat && row.Message == "Mensagem fictícia da sala"));
            }
            async Task ConfigureConversationsAsync(bool enabled)
            {
                const string settingsPath = "/team/portal-requests";
                var settingsToken = ExtractAntiforgeryToken(await s.Admin.GetStringAsync(settingsPath));
                using var saved = await s.Admin.PostAsync(settingsPath + "?handler=Conversations",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = settingsToken,
                        ["ConversationsEnabled"] = enabled ? "true" : "false",
                    }));
                Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
            }

            await ConfigureConversationsAsync(false);
            var roomWithoutChat = WebUtility.HtmlDecode(await portal.GetStringAsync(path));
            Assert.Contains("Sala de atendimento", roomWithoutChat);
            Assert.DoesNotContain("Conversa da reunião", roomWithoutChat);
            Assert.DoesNotContain("Resposta fictícia do escritório", roomWithoutChat);
            Assert.Contains("Resposta fictícia do escritório", WebUtility.HtmlDecode(await s.Colleague.GetStringAsync(path)));
            Assert.Equal(bytes, await portal.GetByteArrayAsync(Download(documentId, deliveredId)));
            using var supportUnavailable = await portal.GetAsync($"/portal/support?conversationId={room.Chat}");
            Assert.Equal(HttpStatusCode.Redirect, supportUnavailable.StatusCode);
            Assert.Equal("/portal", supportUnavailable.Headers.Location?.OriginalString);
            Assert.DoesNotContain("href=\"/portal/support\"", await portal.GetStringAsync("/portal"));
            using var blockedMessage = await Send(portal, token, Guid.NewGuid(), "Mensagem bloqueada pela configuração");
            Assert.Equal(HttpStatusCode.Forbidden, blockedMessage.StatusCode);
            using var blockedForm = await portal.PostAsync(path + "?handler=Message", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token,
                    ["requestId"] = Guid.NewGuid().ToString(), ["message"] = "Envio pelo formulário durante a pausa" }));
            Assert.Equal(HttpStatusCode.Forbidden, blockedForm.StatusCode);
            var paused = await portal.GetFromJsonAsync<LiveState>("/api/live/state");
            Assert.NotNull(paused);
            Assert.Equal(0, paused.UnreadMessages);
            Assert.Null(paused.AlertAt);

            await ConfigureConversationsAsync(true);
            var restoredRoom = WebUtility.HtmlDecode(await portal.GetStringAsync(path));
            Assert.Contains("Resposta fictícia do escritório", restoredRoom);
            Assert.DoesNotContain("Mensagem bloqueada pela configuração", restoredRoom);
            Assert.DoesNotContain("Envio pelo formulário durante a pausa", restoredRoom);

            await ConfigurePortalMeetingsAsync(s, false);
            foreach (var url in new[] { "/portal/appointments", path, Download(documentId, deliveredId) })
            {
                using var blocked = await portal.GetAsync(url);
                Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            }

            var homeWithoutMeetings = await portal.GetStringAsync("/portal");
            Assert.DoesNotContain("href=\"/portal/appointments\"", homeWithoutMeetings);
            var conversationWithoutMeetings = await portal.GetStringAsync($"/portal/support?conversationId={room.Chat}");
            Assert.DoesNotContain("Solicitar horário", WebUtility.HtmlDecode(conversationWithoutMeetings));
            using var refusedRoomMessage = await Send(portal, token, Guid.NewGuid(), "Envio com reuniões pausadas");
            Assert.Equal(HttpStatusCode.Forbidden, refusedRoomMessage.StatusCode);
            Assert.Contains("Sala de atendimento", await s.Colleague.GetStringAsync(path));
            Assert.Equal(bytes, await portal.GetByteArrayAsync($"/portal/documents?handler=Download&documentId={documentId}&versionId={deliveredId}"));

            await ConfigurePortalMeetingsAsync(s, true);
            var restoredMeetings = WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/appointments"));
            Assert.Contains("Entrar na sala", restoredMeetings);
            var restoredMeetingRoom = WebUtility.HtmlDecode(await portal.GetStringAsync(path));
            Assert.Contains("Resposta fictícia do escritório", restoredMeetingRoom);
            Assert.DoesNotContain("Envio com reuniões pausadas", restoredMeetingRoom);

            Assert.Equal(HttpStatusCode.Forbidden, (await portal.PostAsync(path + "?handler=Finish",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await s.Colleague.PostAsync(path + "?handler=Finish", new FormUrlEncodedContent([]))).StatusCode);
            using var finished = await s.Colleague.PostAsync(path + "?handler=Finish&periodo=hoje", new FormUrlEncodedContent(
                new Dictionary<string, string> { ["__RequestVerificationToken"] = officeToken }));
            Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
            Assert.Equal(today, finished.Headers.Location?.OriginalString);
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(Download(documentId, deliveredId))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(portal, token, operation, "Mensagem fictícia da sala")).StatusCode); // A receipt does not reopen a room.
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(s.Colleague, officeToken, Guid.NewGuid(), "Envio após encerramento")).StatusCode);
            Assert.DoesNotContain("Entrar na sala", await portal.GetStringAsync("/portal/appointments"));
            Assert.Equal(bytes, await portal.GetByteArrayAsync($"/portal/documents?handler=Download&documentId={documentId}&versionId={deliveredId}"));
            var inbox = await portal.GetStringAsync("/portal/support");
            var conversationPath = $"/portal/support?conversationId={room.Chat}";
            Assert.Contains($"href=\"{conversationPath}\"", inbox);
            Assert.Contains("Mensagem fictícia da sala", WebUtility.HtmlDecode(await portal.GetStringAsync(conversationPath)));
        }
        finally
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var storage = scope.ServiceProvider.GetRequiredService<IClientDocumentStorage>();
            foreach (var key in files) await storage.DeleteAsync(key, default);
        }
    }

    private static async Task ConfigurePortalMeetingsAsync(OfficeScenario scenario, bool enabled)
    {
        const string path = "/team/portal-requests";
        var token = ExtractAntiforgeryToken(await scenario.Admin.GetStringAsync(path));
        using var response = await scenario.Admin.PostAsync(path + "?handler=Meetings",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["MeetingsEnabled"] = enabled ? "true" : "false",
                ["__RequestVerificationToken"] = token,
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<(Guid Id, Guid Chat, DateTimeOffset Start)> AdmittedRoomAsync(OfficeScenario s, bool admit = true)
    {
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(13), TimeSpan.Zero);
        s.Factory.Clock.FixedNow = start.AddHours(-1);
        var chat = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Sala integrada fictícia");
        var id = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAppointmentService>();
            await service.RequestAsync(s.ClientId, s.ContactId, id, chat, start, default);
            await service.ConfirmAsync(s.MemberId, id, default);
            s.Factory.Clock.FixedNow = start.AddMinutes(-5);
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().ArriveAsync(s.ClientId, s.ContactId, id, default);
            s.Factory.Clock.FixedNow = start;
            if (admit) await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().AdmitAsync(s.MemberId, id, default);
        }
        return (id, chat, start);
    }
}

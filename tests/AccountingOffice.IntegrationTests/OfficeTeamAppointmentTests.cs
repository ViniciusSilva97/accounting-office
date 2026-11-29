using System.Globalization;
using System.Net;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Appointment_forms_link_the_existing_conversation_and_preserve_idempotent_history()
    {
        await using var s = await OfficeScenario.CreateAsync();
        const string subject = "Consulta <script>ficticia</script>";
        var conversation = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, subject);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        using var anonymous = Browser(s.Factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/appointments")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/portal/appointments")).StatusCode);
        var html = await portal.GetStringAsync("/portal/appointments?conversationId=" + conversation);
        Assert.Contains("Solicitar horário", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("<script>ficticia</script>", html);
        var token = ExtractAntiforgeryToken(html);
        var id = Guid.NewGuid();
        var local = DateTime.UtcNow.Date.AddDays(2).AddHours(10).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
        Task<HttpResponseMessage> Request(bool antiforgery = true, string? time = null, Guid? chat = null) =>
            portal.PostAsync("/portal/appointments?handler=Request", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = antiforgery ? token : "",
                ["Input.OperationId"] = id.ToString(), ["Input.ConversationId"] = (chat ?? conversation).ToString(),
                ["Input.LocalStart"] = time ?? local,
                ["clientId"] = Guid.NewGuid().ToString(), ["contactId"] = Guid.NewGuid().ToString(),
            }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Request(false)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await portal.PostAsync("/portal/appointments?handler=Request",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token,
                ["Input.ConversationId"] = conversation.ToString(), ["Input.LocalStart"] = local }))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Request(time: "data inválida")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Request(chat: Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Request()).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Request()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Request(time: DateTime.UtcNow.Date.AddDays(3)
            .ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture))).StatusCode);
        var officeHtml = await s.Admin.GetStringAsync("/appointments");
        Assert.DoesNotContain("<script>ficticia</script>", officeHtml);
        Assert.Contains(subject, WebUtility.HtmlDecode(officeHtml));
        Assert.Contains("conversation-" + conversation, officeHtml);
        Assert.DoesNotContain($"id=\"appointment-{id}\"", await s.Admin.GetStringAsync("/appointments?periodo=hoje"));
        Assert.Contains($"id=\"appointment-{id}\"", await s.Admin.GetStringAsync("/appointments?periodo=semana"));
        var officeToken = ExtractAntiforgeryToken(officeHtml);
        Task<HttpResponseMessage> Confirm(string csrf) => s.Admin.PostAsync("/appointments?handler=Confirm",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = csrf,
                ["appointmentId"] = id.ToString() }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Confirm("")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Confirm(officeToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Confirm(officeToken)).StatusCode);
        Assert.Contains("Confirmado", await portal.GetStringAsync("/portal/appointments"));
        Task<HttpResponseMessage> Cancel() => portal.PostAsync("/portal/appointments?handler=Cancel",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token,
                ["appointmentId"] = id.ToString() }));
        Assert.Equal(HttpStatusCode.Redirect, (await Cancel()).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Cancel()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Confirm(officeToken)).StatusCode);
        Assert.Contains("Cancelado", await portal.GetStringAsync("/portal/appointments"));
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var item = Assert.Single(await db.Set<Appointment>().AsNoTracking().ToArrayAsync());
        Assert.Equal(s.ClientId, item.ClientId);
        Assert.Equal(s.ContactId, item.RequestedById);
        Assert.Equal(conversation, item.ConversationId);
        Assert.Equal(s.AdminId, item.AssigneeId);
        Assert.Equal(AppointmentStatus.Cancelled, item.Status);
        Assert.Equal(AppointmentTime.ParseLocal(local, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")), item.StartsAt);
        var events = await db.Set<AppointmentActivity>().Where(row => row.AppointmentId == id).ToArrayAsync();
        Assert.Equal(s.ContactId, Assert.Single(events, row => row.Type == AppointmentActivityType.Requested).ActorId);
        Assert.Equal(s.AdminId, Assert.Single(events, row => row.Type == AppointmentActivityType.Confirmed).ActorId);
        Assert.Equal(s.ContactId, Assert.Single(events, row => row.Type == AppointmentActivityType.Cancelled).ActorId);
        Assert.Equal(AppointmentActorKind.ClientContact, events.Single(row => row.Type == AppointmentActivityType.Requested).ActorKind);
    }

    [Fact]
    public async Task Concurrent_confirmations_respect_member_capacity_across_clients_and_allow_adjacent_times()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var firstChat = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Primeiro cliente");
        Guid otherClient;
        Guid otherContact;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            otherClient = await db.Clients.Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
            var snapshot = await scope.ServiceProvider.GetRequiredService<AddClientContactHandler>().HandleAsync(
                new(s.AdminId, otherClient, "Contato da outra empresa", "other-appointment@example.com", null, ClientContactRole.Finance), default);
            otherContact = snapshot.Contacts.Single().Id;
            await scope.ServiceProvider.GetRequiredService<AccountingOffice.Application.Abstractions.IOfficeTeamAdministration>()
                .AssignAsync(s.AdminId, s.MemberId, otherClient, default);
        }
        var secondChat = await AppointmentConversationAsync(s.Factory, otherClient, otherContact, "Segundo cliente");
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(3).AddHours(12), TimeSpan.Zero);
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        async Task Run(Func<IAppointmentService, Task> operation)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await operation(scope.ServiceProvider.GetRequiredService<IAppointmentService>());
        }
        await Run(service => service.RequestAsync(s.ClientId, s.ContactId, first, firstChat, start, default));
        await Run(service => service.RequestAsync(otherClient, otherContact, second, secondChat, start, default));
        async Task<bool> Confirm(Guid appointmentId, Guid actorId)
        {
            try { await Run(service => service.ConfirmAsync(actorId, appointmentId, default)); return true; }
            catch (DomainConflictException) { return false; }
        }
        Assert.Single(await Task.WhenAll(Confirm(first, s.AdminId), Confirm(second, s.AdminId)), value => value);
        Guid confirmed;
        Guid pending;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            confirmed = await db.Set<Appointment>().Where(row => row.Status == AppointmentStatus.Confirmed).Select(row => row.Id).SingleAsync();
            pending = await db.Set<Appointment>().Where(row => row.Status == AppointmentStatus.Pending).Select(row => row.Id).SingleAsync();
        }
        Assert.True(await Confirm(pending, s.MemberId)); // Different attendees have separate capacity.
        var adjacent = Guid.NewGuid();
        await Run(service => service.RequestAsync(s.ClientId, s.ContactId, adjacent, firstChat, start.AddMinutes(30), default));
        Assert.True(await Confirm(adjacent, s.AdminId));
        var overlap = Guid.NewGuid();
        await Run(service => service.RequestAsync(s.ClientId, s.ContactId, overlap, firstChat, start.AddMinutes(15), default));
        Assert.False(await Confirm(overlap, s.AdminId));
        await Run(service => service.CancelOfficeAsync(s.AdminId, confirmed, default));
        var replacement = Guid.NewGuid();
        await Run(service => service.RequestAsync(s.ClientId, s.ContactId, replacement, firstChat, start, default));
        Assert.True(await Confirm(replacement, s.AdminId));
        var sameRequest = Guid.NewGuid();
        await Run(service => service.RequestAsync(s.ClientId, s.ContactId, sameRequest, firstChat, start.AddHours(2), default));
        Assert.Single(await Task.WhenAll(Confirm(sameRequest, s.AdminId), Confirm(sameRequest, s.MemberId)), value => value);
        await using var finalScope = s.Factory.Services.CreateAsyncScope();
        var finalDb = finalScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Single(await finalDb.Set<AppointmentActivity>().Where(row => row.AppointmentId == sameRequest
            && row.Type == AppointmentActivityType.Confirmed).ToArrayAsync());
    }

    private static async Task<Guid> AppointmentConversationAsync(AccountingOfficeApiFactory factory,
        Guid clientId, Guid contactId, string subject)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<OpenSupportConversationHandler>().HandleAsync(
            new(clientId, contactId, subject, "Atendimento fictício para teste de agenda.", null, null), default)).Id;
    }

    private static async Task<HttpClient> AppointmentPortalBrowserAsync(AccountingOfficeApiFactory factory, Guid clientId, Guid contactId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var officeId = await db.Clients.Where(row => row.Id == clientId).Select(row => row.OfficeId).SingleAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "appointments-client@example.com", Email = "appointments-client@example.com",
            EmailConfirmed = true, FullName = "Contato da agenda", OfficeId = officeId, ClientId = clientId, ClientContactId = contactId,
            UserKind = ApplicationUserKind.ClientContact, PortalAccessEnabled = true };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return PortalBrowser(factory, await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>().CreateAsync(user));
    }
}

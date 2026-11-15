using System.Net;
using System.Net.Http.Json;
using AccountingOffice.Api.Video;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Invited_contacts_and_staff_accept_individually_use_the_room_and_cannot_take_video_or_moderation()
    {
        using var files = new TemporaryDocumentFiles();
        await using var s = await OfficeScenario.CreateAsync(documentStorageRoot: files.Root);
        var room = await AdmittedRoomAsync(s, admit: false);
        var contact = await GuestContactAsync(s, "Convidado da empresa");
        using var guest = await GuestPortalAsync(s, contact);
        var path = $"/appointments/{room.Id}/participants";
        var roomPath = $"/appointments/{room.Id}/room";
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync(path)).StatusCode);
        var hostHtml = await s.Colleague.GetStringAsync(path);
        Assert.Contains("Convidar contato", hostHtml);
        var contactInvite = Guid.NewGuid(); var memberInvite = Guid.NewGuid();
        async Task<HttpResponseMessage> Post(HttpClient browser, string handler, Dictionary<string, string> fields, bool csrf = true)
        {
            if (csrf) fields["__RequestVerificationToken"] = ExtractAntiforgeryToken(await browser.GetStringAsync(path));
            return await browser.PostAsync(path + "?handler=" + handler, new FormUrlEncodedContent(fields));
        }
        Dictionary<string, string> Invite(Guid operation, Guid target) => new() { ["operationId"] = operation.ToString(), ["guestId"] = target.ToString() };
        Dictionary<string, string> Invitation(Guid id) => new() { ["invitationId"] = id.ToString() };
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(s.Colleague, "InviteContact", Invite(contactInvite, contact), false)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Colleague, "InviteContact", Invite(contactInvite, contact))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Colleague, "InviteMember", Invite(memberInvite, s.AdminId))).StatusCode);
        Assert.Contains("Ver meu convite", await guest.GetStringAsync("/portal/appointments"));
        Assert.Contains("Ver meu convite", await s.Admin.GetStringAsync("/appointments"));
        var guestHtml = await guest.GetStringAsync(path);
        Assert.Contains("Aceitar convite", guestHtml);
        Assert.DoesNotContain(memberInvite.ToString(), guestHtml);
        Assert.DoesNotContain("Convidar integrante", guestHtml);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(guest, "Accept", Invitation(memberInvite))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(guest, "Accept", Invitation(contactInvite))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(guest, "Accept", Invitation(contactInvite))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Admin, "Accept", Invitation(memberInvite))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync(roomPath)).StatusCode);
        var early = await Post(s.Colleague, "Admit", Invitation(contactInvite));
        Assert.Equal(HttpStatusCode.OK, early.StatusCode);
        Assert.Contains("Inicie o atendimento", WebUtility.HtmlDecode(await early.Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(s.Admin, "Admit", Invitation(contactInvite))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(guest, "InviteMember", Invite(Guid.NewGuid(), s.AdminId))).StatusCode);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().AdmitAsync(s.MemberId, room.Id, default);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Colleague, "Admit", Invitation(contactInvite))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Colleague, "Admit", Invitation(memberInvite))).StatusCode);
        guestHtml = WebUtility.HtmlDecode(await guest.GetStringAsync(roomPath));
        Assert.Contains("Como convidado", guestHtml);
        Assert.DoesNotContain("id=\"video-join\"", guestHtml);
        var staffHtml = await s.Admin.GetStringAsync(roomPath);
        Assert.DoesNotContain("Encerrar atendimento", staffHtml);
        Assert.DoesNotContain("Gerenciar participantes", staffHtml);
        Assert.Contains("Entrar na sala", await guest.GetStringAsync("/portal/appointments"));
        var token = ExtractAntiforgeryToken(guestHtml); var operation = Guid.NewGuid();
        async Task<HttpResponseMessage> Send() 
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/live/message")
            {
                Content = JsonContent.Create(new { RequestId = operation, ClientId = s.ClientId,
                    ConversationId = room.Chat, Message = "Mensagem do convidado", AppointmentId = room.Id }),
            };
            request.Headers.Add("RequestVerificationToken", token);
            return await guest.SendAsync(request);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await Send()).StatusCode);
        Assert.Contains("Mensagem do convidado", await s.Colleague.GetStringAsync(roomPath));
        Guid hiddenDocument, hiddenVersion;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider; var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(row => row.Id == s.ClientId);
            using var bytes = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("%PDF-1.7\nDocumento interno fictício\n%%EOF"));
            var stored = await services.GetRequiredService<IClientDocumentStorage>().SaveAsync(bytes, "interno-convidado.pdf", "application/pdf", default);
            var document = ClientDocument.Create(client.OfficeId, client.Id, ClientDocumentActorKind.OfficeMember, s.MemberId,
                "Documento interno do atendimento", ClientDocumentCategory.Fiscal, null, stored, room.Start);
            hiddenDocument = document.Id; hiddenVersion = document.Versions.Single().Id;
            db.ClientDocuments.Add(document); await db.SaveChangesAsync();
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            var principalFactory = services.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();
            foreach (var email in new[] { GuestEmail(contact), "admin@example.com" })
            {
                var principal = await principalFactory.CreateAsync((await users.FindByEmailAsync(email))!);
                await Assert.ThrowsAsync<DomainValidationException>(() =>
                    services.GetRequiredService<VideoAuthorization>().RequireAsync(principal, room.Id, default));
            }
        }
        var download = roomPath + $"?handler=Download&documentId={hiddenDocument}&versionId={hiddenVersion}";
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync(download)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync(download)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.PostAsync(roomPath + "?handler=Finish",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = ExtractAntiforgeryToken(staffHtml) }))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Colleague, "Revoke", Invitation(contactInvite))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync(roomPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send()).StatusCode); // A prior receipt cannot bypass revocation.
        Assert.Contains("Revogado", await guest.GetStringAsync(path));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            Assert.Equal(7, await services.GetRequiredService<AccountingOfficeDbContext>().Set<AppointmentParticipantActivity>().CountAsync());
            await services.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, room.Id, default);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync(roomPath)).StatusCode);
        Assert.DoesNotContain("Entrar na sala", await s.Admin.GetStringAsync("/appointments"));
    }

    [Fact]
    public async Task Guest_capacity_and_duplicate_requests_are_serialized_without_resurrecting_revoked_invites()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        var contacts = new[] { await GuestContactAsync(s, "Convidado A"), await GuestContactAsync(s, "Convidado B"), await GuestContactAsync(s, "Convidado C") };
        var ids = contacts.Select(_ => Guid.NewGuid()).ToArray();
        async Task<bool> Invite(int index)
        {
            try
            {
                await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, ids[index],
                    AppointmentActorKind.ClientContact, contacts[index], default));
                return true;
            }
            catch (DomainConflictException) { return false; }
        }
        var results = await Task.WhenAll(Invite(0), Invite(1), Invite(2));
        Assert.Equal(2, results.Count(value => value));
        var first = Array.FindIndex(results, value => value);
        await Task.WhenAll(Invite(first), Invite(first));
        await WithParticipantsAsync(s, service => service.RevokeGuestAsync(s.MemberId, room.Id, ids[first], default));
        await Assert.ThrowsAsync<DomainConflictException>(() => WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId,
            room.Id, ids[first], AppointmentActorKind.ClientContact, contacts[first], default)));
        var replacement = Guid.NewGuid();
        await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, replacement,
            AppointmentActorKind.ClientContact, contacts[first], default));
        await Assert.ThrowsAsync<DomainConflictException>(() => WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId,
            room.Id, replacement, AppointmentActorKind.OfficeMember, s.AdminId, default)));
        await using var check = s.Factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal(2, await db.Set<AppointmentParticipant>().CountAsync(row => row.RevokedAt == null));
        Assert.Equal(3, await db.Set<AppointmentParticipant>().CountAsync());
        Assert.Equal(3, await db.Set<AppointmentParticipantActivity>().CountAsync(row => row.Type == AppointmentParticipantAction.Invited));
    }

    [Fact]
    public async Task Guest_eligibility_and_current_permissions_are_required_even_after_invitation()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        var contact = await GuestContactAsync(s, "Convidado ativo");
        Guid otherClient, outsider, viewer, foreign;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider; var db = services.GetRequiredService<AccountingOfficeDbContext>();
            var host = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            otherClient = await db.Clients.Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
            var noAssignment = new TeamMember(host.OfficeId, "unassigned-guest@example.com", "Sem carteira", TeamRole.Analyst, room.Start);
            var readOnly = new TeamMember(host.OfficeId, "viewer-guest@example.com", "Consulta", TeamRole.Viewer, room.Start);
            db.TeamMembers.AddRange(noAssignment, readOnly); await db.SaveChangesAsync();
            var identity = new ApplicationUser { Id = Guid.NewGuid(), UserName = noAssignment.Email, Email = noAssignment.Email,
                EmailConfirmed = true, FullName = noAssignment.FullName, OfficeId = noAssignment.OfficeId,
                TeamMemberId = noAssignment.Id, Role = noAssignment.Role, UserKind = ApplicationUserKind.OfficeMember };
            Assert.True((await services.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(identity)).Succeeded);
            outsider = noAssignment.Id; viewer = readOnly.Id;
            await services.GetRequiredService<IOfficeTeamAdministration>().AssignAsync(s.AdminId, viewer, s.ClientId, default);
            var foreignMember = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
            db.Entry(foreignMember).Property(row => row.IsActive).CurrentValue = true; foreign = foreignMember.Id;
            await db.SaveChangesAsync();
        }
        var otherContact = await GuestContactAsync(s, "Outra empresa", otherClient);
        async Task Denied(Guid actor, AppointmentActorKind kind, Guid target)
        {
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithParticipantsAsync(s, service =>
                service.InviteAsync(actor, room.Id, Guid.NewGuid(), kind, target, default)));
        }
        await Denied(s.AdminId, AppointmentActorKind.ClientContact, contact);
        await Denied(s.MemberId, AppointmentActorKind.ClientContact, otherContact);
        await Denied(s.MemberId, AppointmentActorKind.OfficeMember, outsider);
        await Denied(s.MemberId, AppointmentActorKind.OfficeMember, viewer);
        await Denied(s.MemberId, AppointmentActorKind.OfficeMember, foreign);
        await Denied(foreign, AppointmentActorKind.ClientContact, contact);
        var id = Guid.NewGuid();
        await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, id, AppointmentActorKind.ClientContact, contact, default));
        await WithParticipantsAsync(s, service => service.AcceptPortalAsync(s.ClientId, contact, room.Id, id, default));
        await WithParticipantsAsync(s, service => service.AdmitGuestAsync(s.MemberId, room.Id, id, default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            db.Entry(await db.ClientContacts.SingleAsync(row => row.Id == contact)).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithParticipantsAsync(s, service =>
            service.AcceptPortalAsync(s.ClientId, contact, room.Id, id, default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => scope.ServiceProvider.GetRequiredService<IAppointmentRoomAccess>()
                .RequirePortalAsync(s.ClientId, contact, room.Id, default));
        await WithParticipantsAsync(s, service => service.RevokeGuestAsync(s.MemberId, room.Id, id, default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().AssignAsync(s.AdminId, outsider, s.ClientId, default);
        var staffId = Guid.NewGuid();
        await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, staffId, AppointmentActorKind.OfficeMember, outsider, default));
        await WithParticipantsAsync(s, service => service.AcceptOfficeAsync(outsider, room.Id, staffId, default));
        await WithParticipantsAsync(s, service => service.AdmitGuestAsync(s.MemberId, room.Id, staffId, default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            Assert.False((await scope.ServiceProvider.GetRequiredService<IAppointmentRoomAccess>().RequireOfficeAsync(outsider, room.Id, default)).CanUseVideo);
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().RevokeAsync(s.AdminId, outsider, s.ClientId, default);
        }
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => scope.ServiceProvider.GetRequiredService<IAppointmentRoomAccess>()
                .RequireOfficeAsync(outsider, room.Id, default));
    }

    [Fact]
    public async Task Participant_schema_preserves_prior_bookings_and_prevents_scope_mix_duplicates_and_history_edits()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        var contact = await GuestContactAsync(s, "Histórico do convite");
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("AddAppointmentReception");
        Assert.True(await db.Set<Appointment>().AsNoTracking().AnyAsync(row => row.Id == room.Id));
        Assert.True(await db.SupportConversations.AnyAsync(row => row.Id == room.Chat));
        await migrator.MigrateAsync();
        Assert.Empty(await db.Set<AppointmentParticipant>().ToArrayAsync());
        var id = Guid.NewGuid();
        await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, id, AppointmentActorKind.ClientContact, contact, default));
        await WithParticipantsAsync(s, service => service.AcceptPortalAsync(s.ClientId, contact, room.Id, id, default));
        var item = await db.Set<Appointment>().AsNoTracking().SingleAsync(row => row.Id == room.Id);
        db.Set<AppointmentParticipant>().Add(new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.ClientContact, contact, s.MemberId, room.Start));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        var other = await db.Clients.AsNoTracking().SingleAsync(row => row.LegalName == "Outra empresa fiscal");
        var otherContact = await GuestContactAsync(s, "Contato fora do escopo", other.Id);
        db.Set<AppointmentParticipant>().Add(new AppointmentParticipant(Guid.NewGuid(), item, AppointmentActorKind.ClientContact, otherContact, s.MemberId, room.Start));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        var stored = await db.Set<AppointmentParticipant>().SingleAsync(row => row.Id == id);
        db.Entry(stored).Property(row => row.AcceptedAt).CurrentValue = room.Start.AddMinutes(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        stored = await db.Set<AppointmentParticipant>().SingleAsync(row => row.Id == id);
        db.Entry(stored).Property(row => row.ContactId).CurrentValue = otherContact;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        stored = await db.Set<AppointmentParticipant>().SingleAsync(row => row.Id == id);
        db.Remove(stored);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        Assert.Equal(room.Start, (await db.Set<AppointmentParticipant>().AsNoTracking().SingleAsync(row => row.Id == id)).AcceptedAt);
        var history = await db.Set<AppointmentParticipantActivity>().FirstAsync(row => row.ParticipantId == id);
        db.Entry(history).Property(row => row.OccurredAt).CurrentValue = room.Start.AddMinutes(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        history = await db.Set<AppointmentParticipantActivity>().FirstAsync(row => row.ParticipantId == id);
        db.Remove(history);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        Assert.True(await db.Set<Appointment>().AsNoTracking().AnyAsync(row => row.Id == room.Id && row.AdmittedAt != null));
    }

    private static async Task WithParticipantsAsync(OfficeScenario s, Func<IAppointmentParticipantService, Task> action)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IAppointmentParticipantService>());
    }

    private static async Task<Guid> GuestContactAsync(OfficeScenario s, string name, Guid? clientId = null)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var email = "guest-" + Guid.NewGuid().ToString("N") + "@example.com";
        var client = await scope.ServiceProvider.GetRequiredService<AddClientContactHandler>()
            .HandleAsync(new(s.AdminId, clientId ?? s.ClientId, name, email, null, ClientContactRole.Finance), default);
        return client.Contacts.Single(row => row.Email == email).Id;
    }

    private static string GuestEmail(Guid contactId) => $"guest-user-{contactId:N}@example.com";

    private static async Task<HttpClient> GuestPortalAsync(OfficeScenario s, Guid contactId)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var officeId = await db.Clients.Where(row => row.Id == s.ClientId).Select(row => row.OfficeId).SingleAsync();
        var email = GuestEmail(contactId);
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true,
            FullName = "Convidado do teste", OfficeId = officeId, ClientId = s.ClientId, ClientContactId = contactId,
            UserKind = ApplicationUserKind.ClientContact, PortalAccessEnabled = true };
        Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded);
        return PortalBrowser(s.Factory, await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>().CreateAsync(user));
    }
}

using System.Net;
using System.Net.Http.Json;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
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
    public async Task Room_requires_admission_revalidates_participants_and_expires_at_the_end_of_the_window()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s, admit: false);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var path = $"/appointments/{room.Id}/room";
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Colleague.GetAsync(path)).StatusCode);
        Assert.DoesNotContain("Entrar na sala", await portal.GetStringAsync("/portal/appointments"));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().AdmitAsync(s.MemberId, room.Id, default);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync(path)).StatusCode);
        var token = ExtractAntiforgeryToken(await portal.GetStringAsync(path));
        async Task PortalDenied()
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(path)).StatusCode);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/live/message")
            {
                Content = JsonContent.Create(new { RequestId = Guid.NewGuid(), ClientId = s.ClientId,
                    ConversationId = room.Chat, Message = "Acesso revogado", AppointmentId = room.Id }),
            };
            request.Headers.Add("RequestVerificationToken", token);
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.SendAsync(request)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync(path + $"?handler=Download&documentId={Guid.NewGuid()}&versionId={Guid.NewGuid()}")).StatusCode);
        }
        async Task Edit(string target, object value)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            if (target == "contact") db.Entry(await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId)).Property(row => row.IsActive).CurrentValue = (bool)value;
            if (target == "member") db.Entry(await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId)).Property(row => row.IsActive).CurrentValue = (bool)value;
            if (target == "role") db.Entry(await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId)).Property(row => row.Role).CurrentValue = (TeamRole)value;
            if (target == "status") db.Entry(await db.Clients.SingleAsync(row => row.Id == s.ClientId)).Property(row => row.Status).CurrentValue = (ClientStatus)value;
            await db.SaveChangesAsync();
        }
        Guid otherContact, otherClient, foreignMember;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var client = await scope.ServiceProvider.GetRequiredService<AddClientContactHandler>().HandleAsync(new(s.AdminId,
                s.ClientId, "Outro participante", "room-other@example.com", null, ClientContactRole.Finance), default);
            otherContact = client.Contacts.Single(row => row.Email == "room-other@example.com").Id;
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            otherClient = await db.Clients.Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
            var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
            foreignMember = foreign.Id;
            db.Entry(foreign).Property(row => row.IsActive).CurrentValue = true;
            await db.SaveChangesAsync();
        }
        async Task WithAccess(Func<IAppointmentRoomAccess, Task> action)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await action(scope.ServiceProvider.GetRequiredService<IAppointmentRoomAccess>());
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithAccess(access => access.RequirePortalAsync(s.ClientId, otherContact, room.Id, default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithAccess(access => access.RequirePortalAsync(otherClient, s.ContactId, room.Id, default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithAccess(access => access.RequireOfficeAsync(foreignMember, room.Id, default)));
        await Assert.ThrowsAsync<DomainNotFoundException>(() => WithAccess(access => access.RequirePortalAsync(s.ClientId, s.ContactId, Guid.NewGuid(), default)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WithAccess(access => access.LockForMessageAsync(room.Id, default)));
        await Edit("contact", false); await PortalDenied();
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Colleague.GetAsync(path)).StatusCode);
        await Edit("contact", true);
        await Edit("member", false); await PortalDenied();
        await Edit("member", true);
        await Edit("role", TeamRole.Viewer); await PortalDenied();
        await Edit("role", TeamRole.Analyst);
        await Edit("status", ClientStatus.Suspended); await PortalDenied();
        await Edit("status", ClientStatus.Onboarding);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().RevokeAsync(s.AdminId, s.MemberId, s.ClientId, default);
        await PortalDenied();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().AssignAsync(s.AdminId, s.MemberId, s.ClientId, default);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync(path)).StatusCode);
        s.Factory.Clock.FixedNow = room.Start.AddMinutes(30);
        await PortalDenied();
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithAccess(access => access.RequireOfficeAsync(s.MemberId, room.Id, default)));
        Assert.DoesNotContain("Entrar na sala", await portal.GetStringAsync("/portal/appointments"));
        s.Factory.Clock.FixedNow = room.Start.AddMinutes(29);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync(path)).StatusCode);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.UpdateSecurityStampAsync((await users.FindByEmailAsync("appointments-client@example.com"))!);
        }
        Assert.Equal(HttpStatusCode.Redirect, (await portal.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Finishing_room_while_sending_serializes_the_result_and_denies_later_retries()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var path = $"/appointments/{room.Id}/room";
        var token = ExtractAntiforgeryToken(await portal.GetStringAsync(path));
        var operation = Guid.NewGuid();
        async Task<HttpResponseMessage> Send()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/live/message")
            {
                Content = JsonContent.Create(new { RequestId = operation, ClientId = s.ClientId,
                    ConversationId = room.Chat, Message = "Mensagem concorrente da sala", AppointmentId = room.Id }),
            };
            request.Headers.Add("RequestVerificationToken", token);
            return await portal.SendAsync(request);
        }
        async Task Finish()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, room.Id, default);
        }
        var send = Send();
        await Task.WhenAll(send, Finish());
        Assert.True((await send).StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send()).StatusCode);
        await using var check = s.Factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.Equal((await send).StatusCode == HttpStatusCode.NoContent ? 1 : 0,
            await db.SupportConversationEntries.CountAsync(row => row.ConversationId == room.Chat && row.Message == "Mensagem concorrente da sala"));
    }
}

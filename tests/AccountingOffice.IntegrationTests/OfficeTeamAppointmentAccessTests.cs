using System.Net;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Appointments;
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
    public async Task Appointment_access_is_revalidated_and_cancelled_history_cannot_be_rewritten()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var conversation = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Acesso da agenda");
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var start = DateTimeOffset.UtcNow.AddDays(4);
        var id = Guid.NewGuid();
        async Task Run(Func<IAppointmentService, Task> action)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await action(scope.ServiceProvider.GetRequiredService<IAppointmentService>());
        }
        await Run(service => service.RequestAsync(s.ClientId, s.ContactId, id, conversation, start, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ReadPortalAsync(s.ClientId, Guid.NewGuid(), default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.RequestAsync(s.ClientId,
            s.ContactId, Guid.NewGuid(), Guid.NewGuid(), start, default)));
        await Assert.ThrowsAsync<DomainValidationException>(() => Run(service => service.RequestAsync(s.ClientId,
            s.ContactId, Guid.Empty, conversation, start, default)));
        await Assert.ThrowsAsync<DomainValidationException>(() => Run(service => service.RequestAsync(s.ClientId,
            s.ContactId, Guid.NewGuid(), conversation, DateTimeOffset.UtcNow.AddDays(100), default)));
        await Assert.ThrowsAsync<DomainNotFoundException>(() => Run(service => service.ConfirmAsync(s.AdminId, Guid.NewGuid(), default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ReadOfficeAsync(Guid.NewGuid(), default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var foreign = await db.TeamMembers.SingleAsync(row => row.Email == "foreign@example.com");
            db.Entry(foreign).Property(row => row.IsActive).CurrentValue = true;
            var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            db.Entry(member).Property(row => row.Role).CurrentValue = TeamRole.Viewer;
            await db.SaveChangesAsync();
            var service = scope.ServiceProvider.GetRequiredService<IAppointmentService>();
            Assert.Single((await service.ReadOfficeAsync(s.MemberId, default)).Appointments);
            Assert.Empty((await service.ReadOfficeAsync(foreign.Id, default)).Appointments);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.ConfirmAsync(foreign.Id, id, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => service.CancelOfficeAsync(foreign.Id, id, default));
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ConfirmAsync(s.MemberId, id, default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.CancelOfficeAsync(s.MemberId, id, default)));
        Guid otherContact;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            db.Entry(member).Property(row => row.Role).CurrentValue = TeamRole.Analyst;
            db.Entry(member).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
            var client = await scope.ServiceProvider.GetRequiredService<AddClientContactHandler>().HandleAsync(
                new(s.AdminId, s.ClientId, "Outro contato", "another-appointment@example.com", null, ClientContactRole.Finance), default);
            otherContact = client.Contacts.Single(row => row.Email == "another-appointment@example.com").Id;
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ReadOfficeAsync(s.MemberId, default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.CancelPortalAsync(s.ClientId, otherContact, id, default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var contact = await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId);
            db.Entry(contact).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ReadPortalAsync(s.ClientId, s.ContactId, default)));
        await Assert.ThrowsAsync<DomainValidationException>(() => Run(service => service.ConfirmAsync(s.AdminId, id, default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var contact = await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId);
            db.Entry(contact).Property(row => row.IsActive).CurrentValue = true;
            var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            db.Entry(member).Property(row => row.IsActive).CurrentValue = true;
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().RevokeAsync(s.AdminId, s.MemberId, s.ClientId, default);
        }
        await Run(async service => Assert.Empty((await service.ReadOfficeAsync(s.MemberId, default)).Appointments));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ConfirmAsync(s.MemberId, id, default)));
        await Run(service => service.ConfirmAsync(s.AdminId, id, default));
        foreach (var mutation in new[] { "delete", "start", "assignee", "sync" })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var item = await db.Set<Appointment>().SingleAsync(row => row.Id == id);
            if (mutation == "delete" || mutation == "sync") db.Remove(item);
            if (mutation == "start") db.Entry(item).Property(row => row.StartsAt).CurrentValue = start.AddHours(1);
            if (mutation == "assignee") db.Entry(item).Property(row => row.AssigneeId).CurrentValue = s.MemberId;
            if (mutation == "sync") Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            else await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        foreach (var mutation in new[] { "delete", "rewrite" })
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var entry = await db.Set<AppointmentActivity>().FirstAsync(row => row.AppointmentId == id);
            if (mutation == "delete") db.Remove(entry);
            else db.Entry(entry).Property(row => row.OccurredAt).CurrentValue = DateTimeOffset.UtcNow.AddDays(1);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await Run(service => service.CancelPortalAsync(s.ClientId, s.ContactId, id, default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var item = await db.Set<Appointment>().SingleAsync(row => row.Id == id);
            db.Entry(item).Property(row => row.Status).CurrentValue = AppointmentStatus.Confirmed;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.UpdateSecurityStampAsync((await users.FindByEmailAsync("appointments-client@example.com"))!);
        }
        Assert.Equal(HttpStatusCode.Redirect, (await portal.GetAsync("/portal/appointments")).StatusCode);
    }
}

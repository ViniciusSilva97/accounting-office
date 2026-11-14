using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Concurrent_arrival_and_cancellation_cannot_reopen_a_cancelled_reception()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(13), TimeSpan.Zero);
        s.Factory.Clock.FixedNow = start.AddHours(-1);
        var chat = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Cancelamento da recepção");
        var id = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAppointmentService>();
            await service.RequestAsync(s.ClientId, s.ContactId, id, chat, start, default);
            await service.ConfirmAsync(s.MemberId, id, default);
        }
        s.Factory.Clock.FixedNow = start.AddMinutes(-5);
        async Task<bool> Arrive()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().ArriveAsync(s.ClientId, s.ContactId, id, default);
                return true;
            }
            catch (DomainValidationException) { return false; }
        }
        async Task Cancel()
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IAppointmentService>().CancelPortalAsync(s.ClientId, s.ContactId, id, default);
        }
        var arrival = Arrive();
        await Task.WhenAll(arrival, Cancel());
        s.Factory.Clock.FixedNow = start;
        await using var check = s.Factory.Services.CreateAsyncScope();
        var reception = check.ServiceProvider.GetRequiredService<IAppointmentReceptionService>();
        await Assert.ThrowsAsync<DomainValidationException>(() => reception.AdmitAsync(s.MemberId, id, default));
        await Assert.ThrowsAsync<DomainValidationException>(() => reception.ArriveAsync(s.ClientId, s.ContactId, id, default));
        var db = check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var item = await db.Set<Appointment>().AsNoTracking().SingleAsync(row => row.Id == id);
        Assert.Equal(AppointmentStatus.Cancelled, item.Status);
        Assert.Equal(AppointmentReceptionState.Cancelled, item.ReceptionAt(start));
        Assert.Null(item.AdmittedAt);
        Assert.Equal(await arrival, await db.Set<AppointmentActivity>().AnyAsync(row => row.AppointmentId == id
            && row.Type == AppointmentActivityType.Arrived));
    }

    [Fact]
    public async Task Reception_revalidates_contact_assignee_and_client_access_before_each_transition()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(13), TimeSpan.Zero);
        s.Factory.Clock.FixedNow = start.AddHours(-1);
        var chat = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Acesso da recepção");
        var id = Guid.NewGuid();
        Guid otherContact;
        Guid otherClient;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAppointmentService>();
            await service.RequestAsync(s.ClientId, s.ContactId, id, chat, start, default);
            await service.ConfirmAsync(s.MemberId, id, default);
            var client = await scope.ServiceProvider.GetRequiredService<AddClientContactHandler>().HandleAsync(
                new(s.AdminId, s.ClientId, "Outro contato", "reception-other@example.com", null, ClientContactRole.Finance), default);
            otherContact = client.Contacts.Single(row => row.Email == "reception-other@example.com").Id;
            otherClient = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Clients
                .Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
        }
        async Task Run(Func<IAppointmentReceptionService, Task> action)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            await action(scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>());
        }
        s.Factory.Clock.FixedNow = start.AddMinutes(-5);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ArriveAsync(s.ClientId, otherContact, id, default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ArriveAsync(otherClient, s.ContactId, id, default)));
        await Assert.ThrowsAsync<DomainNotFoundException>(() => Run(service => service.ArriveAsync(s.ClientId, s.ContactId, Guid.NewGuid(), default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            db.Entry(member).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<DomainValidationException>(() => Run(service => service.ArriveAsync(s.ClientId, s.ContactId, id, default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var member = await db.TeamMembers.SingleAsync(row => row.Id == s.MemberId);
            db.Entry(member).Property(row => row.IsActive).CurrentValue = true;
            await db.SaveChangesAsync();
        }
        await Run(service => service.ArriveAsync(s.ClientId, s.ContactId, id, default));
        s.Factory.Clock.FixedNow = start;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var contact = await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId);
            db.Entry(contact).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.ArriveAsync(s.ClientId, s.ContactId, id, default)));
        await Assert.ThrowsAsync<DomainValidationException>(() => Run(service => service.AdmitAsync(s.MemberId, id, default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var contact = await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId);
            db.Entry(contact).Property(row => row.IsActive).CurrentValue = true;
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().RevokeAsync(s.AdminId, s.MemberId, s.ClientId, default);
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => Run(service => service.AdmitAsync(s.MemberId, id, default)));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IOfficeTeamAdministration>().AssignAsync(s.AdminId, s.MemberId, s.ClientId, default);
        await Run(service => service.AdmitAsync(s.MemberId, id, default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var contact = await db.ClientContacts.SingleAsync(row => row.Id == s.ContactId);
            db.Entry(contact).Property(row => row.IsActive).CurrentValue = false;
            await db.SaveChangesAsync();
        }
        s.Factory.Clock.FixedNow = start.AddMinutes(31);
        await Run(service => service.FinishAsync(s.MemberId, id, default)); // Closing is allowed even after contact revocation.
        await using var finalScope = s.Factory.Services.CreateAsyncScope();
        var finalDb = finalScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.NotNull((await finalDb.Set<Appointment>().SingleAsync(row => row.Id == id)).FinishedAt);
    }
}

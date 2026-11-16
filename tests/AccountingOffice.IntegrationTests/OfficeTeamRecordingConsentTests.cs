using System.Net;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task WithConsentsAsync(OfficeScenario s, Func<IAppointmentRecordingConsentService, Task> action)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IAppointmentRecordingConsentService>());
    }

    [Fact]
    public async Task Recording_consent_is_individual_idempotent_and_never_enables_capture()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        var id = Guid.NewGuid(); var policy = AppointmentRecordingConsent.CurrentPolicyVersion;
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithConsentsAsync(s, service => service.RequestConsentAsync(s.AdminId, room.Id, id, default)));
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, id, default));
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, id, default));
        await WithConsentsAsync(s, async service =>
        {
            var view = await service.ReadConsentPortalAsync(s.ClientId, s.ContactId, room.Id, default);
            Assert.Equal(id, view.RequestId); Assert.True(view.IsCurrent); Assert.False(view.CanCapture); Assert.False(view.IsHost);
            Assert.Equal(2, view.Participants.Count); Assert.All(view.Participants, p => Assert.Null(p.ConfirmedAt));
        });
        await Assert.ThrowsAsync<DomainConflictException>(() => WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, id, "stale", default)));
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, id, policy, default));
        s.Factory.Clock.FixedNow = room.Start.AddSeconds(1);
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, s.ContactId, room.Id, id, policy, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.MemberId, room.Id, id, policy, default));
        await WithConsentsAsync(s, async service =>
        {
            var view = await service.ReadConsentOfficeAsync(s.MemberId, room.Id, default);
            Assert.Equal(RecordingConsentState.Confirmed, view.State); Assert.False(view.CanCapture);
        });
        await WithConsentsAsync(s, service => service.WithdrawConsentPortalAsync(s.ClientId, s.ContactId, room.Id, id, default));
        await WithConsentsAsync(s, service => service.WithdrawConsentPortalAsync(s.ClientId, s.ContactId, room.Id, id, default));
        await Assert.ThrowsAsync<DomainConflictException>(() => WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, id, default)));
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, Guid.NewGuid(), default));
        await WithConsentsAsync(s, async service => Assert.All((await service.ReadConsentOfficeAsync(s.MemberId, room.Id, default)).Participants, p => Assert.Null(p.ConfirmedAt)));
        await using var check = s.Factory.Services.CreateAsyncScope(); var db = check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var saved = await db.Set<AppointmentRecordingConsent>().Include(row => row.Participants).SingleAsync(row => row.Id == id);
        Assert.Equal(room.Start, saved.Participants.Single(p => p.ContactId == s.ContactId).ConfirmedAt);
        Assert.Equal(RecordingConsentCancellation.ParticipantDeclined, saved.Cancellation);
        Assert.Equal(s.ContactId, saved.CancelledContactId);
    }

    [Fact]
    public async Task New_admission_revocation_and_finish_cancel_preparation_without_inheriting_confirmations()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        var contact = await GuestContactAsync(s, "Convidado da gravação"); var invitation = Guid.NewGuid(); var id = Guid.NewGuid();
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, id, default));
        await WithParticipantsAsync(s, service => service.InviteAsync(s.MemberId, room.Id, invitation, AppointmentActorKind.ClientContact, contact, default));
        await WithParticipantsAsync(s, service => service.AcceptPortalAsync(s.ClientId, contact, room.Id, invitation, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithConsentsAsync(s, service => service.ReadConsentPortalAsync(s.ClientId, contact, room.Id, default)));
        await WithParticipantsAsync(s, service => service.AdmitGuestAsync(s.MemberId, room.Id, invitation, default));
        await WithConsentsAsync(s, async service =>
        {
            var view = await service.ReadConsentOfficeAsync(s.MemberId, room.Id, default);
            Assert.Equal(RecordingConsentState.Cancelled, view.State); Assert.False(view.IsCurrent);
            Assert.Null((await service.ReadConsentPortalAsync(s.ClientId, contact, room.Id, default)).RequestId);
        });
        var next = Guid.NewGuid(); await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, next, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, contact, room.Id, next, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        await WithParticipantsAsync(s, service => service.RevokeGuestAsync(s.MemberId, room.Id, invitation, default));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithConsentsAsync(s, service => service.ConfirmConsentPortalAsync(s.ClientId, contact, room.Id, next, AppointmentRecordingConsent.CurrentPolicyVersion, default)));
        await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, Guid.NewGuid(), default));
        await using (var scope = s.Factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, room.Id, default);
        await using var check = s.Factory.Services.CreateAsyncScope(); var db = check.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        Assert.All(await db.Set<AppointmentRecordingConsent>().ToArrayAsync(), row => Assert.Equal(RecordingConsentState.Cancelled, row.State));
        Assert.Contains(await db.Set<AppointmentRecordingConsent>().ToArrayAsync(), row => row.Cancellation == RecordingConsentCancellation.AppointmentFinished);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, Guid.NewGuid(), default)));
    }

    [Fact]
    public async Task Concurrent_preparation_has_one_active_request_and_room_gates_apply_before_retries()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, Guid.NewGuid(), default))));
        Guid id, otherClient;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var rows = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Set<AppointmentRecordingConsent>().ToArrayAsync();
            id = Assert.Single(rows).Id;
            otherClient = await scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>().Clients
                .Where(row => row.LegalName == "Outra empresa fiscal").Select(row => row.Id).SingleAsync();
        }
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithConsentsAsync(s, service => service.ReadConsentPortalAsync(otherClient, s.ContactId, room.Id, default)));
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.AdminId, room.Id, id, AppointmentRecordingConsent.CurrentPolicyVersion, default)));
        s.Factory.Clock.FixedNow = room.Start.AddMinutes(30);
        await Assert.ThrowsAsync<DomainAuthorizationException>(() => WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, id, default)));
    }

    [Fact]
    public async Task Recording_consent_Razor_requires_antiforgery_explicit_checkbox_and_current_participation()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var path = $"/appointments/{room.Id}/recording-consent"; var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Admin.GetAsync(path)).StatusCode);
        Assert.Contains("Nenhuma gravação", WebUtility.HtmlDecode(await s.Colleague.GetStringAsync(path)));
        async Task<HttpResponseMessage> Post(HttpClient browser, string handler, Dictionary<string, string> fields, bool csrf = true)
        {
            if (csrf) fields["__RequestVerificationToken"] = ExtractAntiforgeryToken(await browser.GetStringAsync(path));
            return await browser.PostAsync(path + "?handler=" + handler, new FormUrlEncodedContent(fields));
        }
        Dictionary<string, string> Confirm(bool yes) => new() { ["requestId"] = id.ToString(), ["policyVersion"] = AppointmentRecordingConsent.CurrentPolicyVersion, ["acknowledged"] = yes.ToString() };
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(s.Colleague, "Request", new() { ["operationId"] = id.ToString() }, false)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(portal, "Request", new() { ["operationId"] = id.ToString() })).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Colleague, "Request", new() { ["operationId"] = id.ToString() })).StatusCode);
        var unconfirmed = await Post(portal, "Confirm", Confirm(false));
        Assert.Equal(HttpStatusCode.OK, unconfirmed.StatusCode); Assert.Contains("marque a", WebUtility.HtmlDecode(await unconfirmed.Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.Redirect, (await Post(portal, "Confirm", Confirm(true))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(s.Colleague, "Confirm", Confirm(true))).StatusCode);
        var html = WebUtility.HtmlDecode(await portal.GetStringAsync(path));
        Assert.Contains("Todos confirmaram", html); Assert.DoesNotContain("mediaDevices", html);
        Assert.Equal(HttpStatusCode.Redirect, (await Post(portal, "Withdraw", new() { ["requestId"] = id.ToString() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync($"/appointments/{room.Id}/room")).StatusCode);
    }

    [Fact]
    public async Task Recording_consent_schema_preserves_prior_rooms_and_immutable_confirmation_history()
    {
        await using var s = await OfficeScenario.CreateAsync(); var room = await AdmittedRoomAsync(s);
        await using var scope = s.Factory.Services.CreateAsyncScope(); var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var migrator = db.GetService<IMigrator>(); await migrator.MigrateAsync("AddAppointmentParticipants");
        Assert.True(await db.Set<Appointment>().AsNoTracking().AnyAsync(row => row.Id == room.Id)); await migrator.MigrateAsync();
        Assert.Empty(await db.Set<AppointmentRecordingConsent>().ToArrayAsync());
        var id = Guid.NewGuid(); await WithConsentsAsync(s, service => service.RequestConsentAsync(s.MemberId, room.Id, id, default));
        await WithConsentsAsync(s, service => service.ConfirmConsentOfficeAsync(s.MemberId, room.Id, id, AppointmentRecordingConsent.CurrentPolicyVersion, default));
        var appointment = await db.Set<Appointment>().AsNoTracking().SingleAsync(row => row.Id == room.Id);
        RecordingConsentActor[] actors = [new(AppointmentActorKind.OfficeMember, s.MemberId, null, "Responsável"),
            new(AppointmentActorKind.ClientContact, s.ContactId, null, "Solicitante")];
        db.Add(new AppointmentRecordingConsent(Guid.NewGuid(), appointment, s.MemberId, actors, room.Start));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await WithConsentsAsync(s, service => service.WithdrawConsentPortalAsync(s.ClientId, s.ContactId, room.Id, id, default));
        var mismatched = new AppointmentRecordingConsent(Guid.NewGuid(), appointment, s.MemberId, actors, room.Start);
        // A row cannot be moved into an unrelated office, even via a direct insert.
        db.Add(mismatched); db.Entry(mismatched).Property(row => row.OfficeId).CurrentValue = Guid.NewGuid();
        var foreignKey = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("23503", Assert.IsType<Npgsql.PostgresException>(foreignKey.InnerException).SqlState); db.ChangeTracker.Clear();
        var confirmation = await db.Set<AppointmentRecordingConfirmation>().SingleAsync(row => row.RequestId == id && row.MemberId == s.MemberId);
        db.Entry(confirmation).Property(row => row.ConfirmedAt).CurrentValue = room.Start.AddSeconds(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        confirmation = await db.Set<AppointmentRecordingConfirmation>().FirstAsync(row => row.RequestId == id);
        db.Remove(confirmation); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        var request = await db.Set<AppointmentRecordingConsent>().SingleAsync(row => row.Id == id);
        db.Entry(request).Property(row => row.PolicyText).CurrentValue = "Política alterada";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        request = await db.Set<AppointmentRecordingConsent>().SingleAsync(row => row.Id == id);
        db.Remove(request); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        request = await db.Set<AppointmentRecordingConsent>().SingleAsync(row => row.Id == id);
        db.Entry(request).Property(row => row.State).CurrentValue = RecordingConsentState.Pending;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        Assert.Equal(AppointmentRecordingConsent.CurrentPolicyText, (await db.Set<AppointmentRecordingConsent>().AsNoTracking().SingleAsync(row => row.Id == id)).PolicyText);
    }
}

using System.Net;
using System.Net.Http.Headers;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Recordings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task<T> WithRecordingHistoryAsync<T>(OfficeScenario s, string root,
        Func<IRecordingHistoryService, AccountingOfficeDbContext, Task<T>> action, bool enabled = true)
    {
        await using var scope = s.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var options = Options.Create(new RecordingCaptureOptions { RootPath = root, HistoryEnabled = enabled });
        var media = new LocalRecordingMediaStorage(new RecordingFinalizationStorage(new RecordingChunkStorage(options), options));
        return await action(new RecordingHistoryService(db, s.Factory.Clock, media, options), db);
    }

    private static Task<Guid> RecordingUserAsync(AccountingOfficeDbContext db, Guid actorId, bool portal = false) =>
        db.Users.Where(u => portal ? u.ClientContactId == actorId : u.TeamMemberId == actorId).Select(u => u.Id).SingleAsync();

    private static WebApplicationFactory<Program> RecordingHistoryFactory(OfficeScenario s, string root) =>
        s.Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            { ["Recordings:HistoryEnabled"] = "true", ["Recordings:RootPath"] = root })));

    private static async Task<HttpClient> ExistingRecordingPortalAsync(WebApplicationFactory<Program> factory, Guid contactId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var user = await db.Users.SingleAsync(u => u.ClientContactId == contactId);
        var principal = await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>().CreateAsync(user);
        var browser = Browser(factory);
        var options = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties
        { IssuedUtc = DateTimeOffset.UtcNow, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) }, IdentityConstants.ApplicationScheme);
        browser.DefaultRequestHeaders.Add("Cookie", options.Cookie.Name + "=" + options.TicketDataFormat.Protect(ticket));
        return browser;
    }

    [Fact]
    public async Task Historical_recording_remains_accessible_after_appointment_end_with_ranges_download_and_head()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        Guid appointmentId;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            appointmentId = await db.Set<AppointmentRecordingCapture>().Where(c => c.Id == id).Select(c => c.AppointmentId).SingleAsync();
            await scope.ServiceProvider.GetRequiredService<IAppointmentReceptionService>().FinishAsync(s.MemberId, appointmentId, default);
        }
        s.Factory.Clock.FixedNow = s.Factory.Clock.UtcNow.AddDays(10);
        await using var factory = RecordingHistoryFactory(s, media.Root);
        using var office = Browser(factory);
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(office, "colega@example.com", "Colleague#2026")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/recordings/{id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/recordings")).StatusCode);
        var html = WebUtility.HtmlDecode(await office.GetStringAsync("/recordings"));
        Assert.Contains("Disponível", html); Assert.Contains(id.ToString(), html);
        Assert.Contains("Assistir gravação", html); Assert.Contains("Gerenciar acesso", html);
        Assert.DoesNotContain(media.Root, html);
        Assert.Contains("<video", await office.GetStringAsync($"/recordings/{id}/watch"));
        Assert.Contains(id.ToString(), await office.GetStringAsync($"/recordings?appointmentId={appointmentId}"));
        Assert.DoesNotContain(id.ToString(), await office.GetStringAsync($"/recordings?appointmentId={Guid.NewGuid()}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await office.GetAsync("/recordings?pageNumber=-1")).StatusCode);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/recordings/{id}/content");
        request.Headers.Range = new RangeHeaderValue(0, 63);
        using var range = await office.SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
        Assert.Equal(bytes[..64], await range.Content.ReadAsByteArrayAsync());
        Assert.Equal("video/webm", range.Content.Headers.ContentType!.MediaType);
        Assert.Equal(bytes.Length, range.Content.Headers.ContentRange!.Length);
        Assert.True(range.Headers.CacheControl!.NoStore);
        Assert.Equal("nosniff", Assert.Single(range.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("same-origin", Assert.Single(range.Headers.GetValues("Cross-Origin-Resource-Policy")));
        using var download = await office.GetAsync($"/api/recordings/{id}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
        using var head = await office.SendAsync(new HttpRequestMessage(HttpMethod.Head, $"/api/recordings/{id}/content"));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode); Assert.Empty(await head.Content.ReadAsByteArrayAsync());
        using var outside = new HttpRequestMessage(HttpMethod.Get, $"/api/recordings/{id}/content");
        outside.Headers.Range = new RangeHeaderValue(bytes.Length + 1, null);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, (await office.SendAsync(outside)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await office.GetAsync($"/api/recordings/{Guid.NewGuid()}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await office.GetAsync($"/recordings/{Guid.NewGuid()}/watch")).StatusCode);
        await WithRecordingHistoryAsync(s, media.Root, async (_, db) =>
        {
            Assert.Contains(await db.Set<RecordingAccessActivity>().ToArrayAsync(), a => a.Type == RecordingAccessActivityType.PlaybackRequested);
            Assert.Contains(await db.Set<RecordingAccessActivity>().ToArrayAsync(), a => a.Type == RecordingAccessActivityType.DownloadRequested);
            return true;
        });
    }

    [Fact]
    public async Task Portal_requires_explicit_independent_permissions_and_revocation_blocks_the_next_range()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        await using var factory = RecordingHistoryFactory(s, media.Root);
        using var office = Browser(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(office, "colega@example.com", "Colleague#2026")).StatusCode);
        using var portal = await ExistingRecordingPortalAsync(factory, s.ContactId);
        var access = $"/recordings/{id}/access";
        Assert.DoesNotContain(id.ToString(), await portal.GetStringAsync("/recordings"));
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync($"/api/recordings/{id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync($"/recordings/{id}/watch")).StatusCode);
        async Task<HttpResponseMessage> Change(bool watch, bool download, bool csrf = true) =>
            await office.PostAsync(access, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["contactId"] = s.ContactId.ToString(), ["canWatch"] = watch.ToString(), ["canDownload"] = download.ToString(),
                ["__RequestVerificationToken"] = csrf ? ExtractAntiforgeryToken(await office.GetStringAsync(access)) : "",
            }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Change(true, false, false)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Change(true, false)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Change(true, false)).StatusCode); // Idempotent, no duplicate grant.
        var listed = WebUtility.HtmlDecode(await portal.GetStringAsync("/recordings"));
        Assert.Contains("Assistir gravação", listed); Assert.DoesNotContain("Baixar gravação", listed);
        Assert.Contains("<video", await portal.GetStringAsync($"/recordings/{id}/watch"));
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync($"/api/recordings/{id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync($"/api/recordings/{id}/download")).StatusCode);
        await ConfigurePortalMeetingsAsync(s, false);
        foreach (var path in new[] { "/recordings", $"/recordings/{id}/watch", $"/api/recordings/{id}/content" })
        {
            using var blocked = await portal.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        }

        Assert.Contains(id.ToString(), await office.GetStringAsync("/recordings"));
        await ConfigurePortalMeetingsAsync(s, true);
        using var restoredPlayback = await portal.GetAsync($"/api/recordings/{id}/content");
        Assert.Equal(HttpStatusCode.OK, restoredPlayback.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Change(false, true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync($"/api/recordings/{id}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.GetAsync($"/recordings/{id}/watch")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await portal.GetAsync($"/api/recordings/{id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Change(false, false)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Change(false, false)).StatusCode);
        using var range = new HttpRequestMessage(HttpMethod.Get, $"/api/recordings/{id}/download");
        range.Headers.Range = new RangeHeaderValue(0, 63);
        Assert.Equal(HttpStatusCode.Forbidden, (await portal.SendAsync(range)).StatusCode);
        Assert.DoesNotContain(id.ToString(), await portal.GetStringAsync("/recordings"));
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            var portalUser = await RecordingUserAsync(db, s.ContactId, true);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.ReadAccessAsync(portalUser, id, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.ChangeAccessAsync(portalUser, id, s.ContactId, true, true, default));
            Assert.Equal(2, await db.Set<RecordingAccessGrant>().CountAsync());
            Assert.All(await db.Set<RecordingAccessGrant>().ToArrayAsync(), g => Assert.NotNull(g.RevokedAt));
            Assert.Equal(4, await db.Set<RecordingAccessActivity>().CountAsync(a => a.GrantId != null));
            return true;
        });
    }

    [Theory]
    [InlineData("portfolio")]
    [InlineData("member")]
    [InlineData("viewer")]
    [InlineData("contact")]
    [InlineData("portal")]
    [InlineData("client")]
    [InlineData("stamp")]
    public async Task Historical_media_rechecks_current_access_on_each_request(string reason)
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            await history.ChangeAccessAsync(await RecordingUserAsync(db, s.MemberId), id, s.ContactId, true, true, default);
            return true;
        });
        await using var factory = RecordingHistoryFactory(s, media.Root);
        using var office = Browser(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(office, "colega@example.com", "Colleague#2026")).StatusCode);
        using var portal = await ExistingRecordingPortalAsync(factory, s.ContactId);
        var testPortal = reason is "contact" or "portal" or "client" or "stamp";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            if (reason == "portfolio")
            {
                var assignment = await db.ClientAssignments.SingleAsync(a => a.ClientId == s.ClientId && a.UserId == s.MemberId && a.RevokedAt == null);
                db.Entry(assignment).Property(a => a.RevokedAt).CurrentValue = s.Factory.Clock.UtcNow;
            }
            if (reason == "member") db.Entry(await db.TeamMembers.SingleAsync(m => m.Id == s.MemberId)).Property(m => m.IsActive).CurrentValue = false;
            if (reason == "viewer") db.Entry(await db.TeamMembers.SingleAsync(m => m.Id == s.MemberId)).Property(m => m.Role).CurrentValue = AccountingOffice.Domain.Identity.TeamRole.Viewer;
            if (reason == "contact") db.Entry(await db.ClientContacts.SingleAsync(c => c.Id == s.ContactId)).Property(c => c.IsActive).CurrentValue = false;
            if (reason == "portal") (await db.Users.SingleAsync(u => u.ClientContactId == s.ContactId)).PortalAccessEnabled = false;
            if (reason == "client") db.Entry(await db.Clients.SingleAsync(c => c.Id == s.ClientId)).Property(c => c.Status).CurrentValue = AccountingOffice.Domain.Clients.ClientStatus.Suspended;
            await db.SaveChangesAsync();
            if (reason == "stamp")
                await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().UpdateSecurityStampAsync(await db.Users.SingleAsync(u => u.ClientContactId == s.ContactId));
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/recordings/{id}/content");
        request.Headers.Range = new RangeHeaderValue(0, 31);
        var status = (await (testPortal ? portal : office).SendAsync(request)).StatusCode;
        Assert.True(status is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, $"Unexpected {status} for {reason}");
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("missing")]
    public async Task Historical_media_fails_closed_when_the_validated_copy_is_changed_or_missing(string failure)
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        var options = Options.Create(FinalizationOptions(media.Root));
        var path = new RecordingFinalizationStorage(new RecordingChunkStorage(options), options).PathFor(id, 1, true);
        if (failure == "missing") File.Delete(path);
        else { bytes[^1] ^= 1; await File.WriteAllBytesAsync(path, bytes); }
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            var user = await RecordingUserAsync(db, s.MemberId);
            var exception = await Assert.ThrowsAsync<DomainConflictException>(() => history.OpenAsync(user, id, false, default));
            Assert.DoesNotContain(media.Root, exception.Message);
            Assert.Empty(await db.Set<RecordingAccessActivity>().ToArrayAsync());
            return true;
        });
    }

    [Fact]
    public async Task Incomplete_media_and_disabled_history_never_produce_an_accessible_file()
    {
        using var media = new RecordingMediaFixture();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, WebMTestBytes);
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            var user = await RecordingUserAsync(db, s.MemberId);
            var row = Assert.Single((await history.ReadAsync(user, null, 0, default)).Rows);
            Assert.Equal("AwaitingValidation", row.State); Assert.False(row.CanWatch); Assert.False(row.CanDownload);
            await Assert.ThrowsAsync<DomainConflictException>(() => history.OpenAsync(user, id, false, default));
            await Assert.ThrowsAsync<DomainConflictException>(() => history.ChangeAccessAsync(user, id, s.ContactId, true, true, default));
            Assert.False((await history.ReadAccessAsync(user, id, default)).Recording.CanManage);
            await Assert.ThrowsAsync<DomainValidationException>(() => history.ReadAsync(user, null, 10001, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.ReadAsync(Guid.NewGuid(), null, 0, default));
            return true;
        });
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            Assert.Equal("Failed", Assert.Single((await history.ReadAsync(await RecordingUserAsync(db, s.MemberId), null, 0, default)).Rows).State);
            return true;
        });
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            var user = await RecordingUserAsync(db, s.MemberId);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.ReadAsync(user, null, 0, default));
            return true;
        }, enabled: false);
    }

    [Fact]
    public async Task Historical_recordings_isolate_companies_offices_and_contact_grants_in_the_database()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        Guid otherContact, otherUser, foreignUser;
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var otherClient = await db.Clients.Where(c => c.LegalName == "Outra empresa fiscal").Select(c => c.Id).SingleAsync();
            var contact = await scope.ServiceProvider.GetRequiredService<AccountingOffice.Application.Clients.AddClientContactHandler>()
                .HandleAsync(new(s.AdminId, otherClient, "Outro contato", "other-recording@example.com", null,
                    AccountingOffice.Domain.Clients.ClientContactRole.Finance), default);
            otherContact = contact.Contacts.Single().Id;
            var officeId = await db.Clients.Where(c => c.Id == otherClient).Select(c => c.OfficeId).SingleAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var other = new ApplicationUser { Id = Guid.NewGuid(), UserName = "other-recording@example.com", Email = "other-recording@example.com",
                EmailConfirmed = true, OfficeId = officeId, ClientId = otherClient, ClientContactId = otherContact,
                UserKind = ApplicationUserKind.ClientContact, PortalAccessEnabled = true };
            Assert.True((await users.CreateAsync(other)).Succeeded); otherUser = other.Id;
            var member = await db.TeamMembers.SingleAsync(m => m.Email == "foreign@example.com");
            db.Entry(member).Property(m => m.IsActive).CurrentValue = true; await db.SaveChangesAsync();
            var foreign = new ApplicationUser { Id = Guid.NewGuid(), UserName = "foreign-recording@example.com", Email = "foreign-recording@example.com",
                EmailConfirmed = true, OfficeId = member.OfficeId, TeamMemberId = member.Id, Role = member.Role,
                UserKind = ApplicationUserKind.OfficeMember };
            Assert.True((await users.CreateAsync(foreign)).Succeeded); foreignUser = foreign.Id;
        }
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            Assert.Empty((await history.ReadAsync(otherUser, null, 0, default)).Rows);
            Assert.Empty((await history.ReadAsync(foreignUser, null, 0, default)).Rows);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.OpenAsync(otherUser, id, false, default));
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.OpenAsync(foreignUser, id, false, default));
            var user = await RecordingUserAsync(db, s.AdminId);
            Assert.True((await history.ReadOneAsync(user, id, default)).CanManage);
            Assert.Empty((await history.ReadAsync(user, null, 1, default)).Rows);
            await Assert.ThrowsAsync<DomainAuthorizationException>(() => history.ChangeAccessAsync(user, id, otherContact, true, true, default));
            var recording = await db.Set<RecordingFinalization>().SingleAsync(r => r.Id == id);
            db.Add(new RecordingAccessGrant(recording, otherContact, s.AdminId, true, false, s.Factory.Clock.UtcNow));
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23503", Assert.IsType<Npgsql.PostgresException>(exception.InnerException).SqlState);
            return true;
        });
    }

    [Fact]
    public async Task Grant_and_access_audit_history_cannot_be_rewritten_or_deleted_in_either_save_path()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            var user = await RecordingUserAsync(db, s.MemberId);
            await history.ChangeAccessAsync(user, id, s.ContactId, true, false, default);
            async Task Reject(Func<Task> mutate)
            {
                await mutate();
                await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
                Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
                db.ChangeTracker.Clear();
            }
            await Reject(async () => db.Remove(await db.Set<RecordingAccessGrant>().SingleAsync()));
            await Reject(async () => db.Entry(await db.Set<RecordingAccessGrant>().SingleAsync()).Property(g => g.CanDownload).CurrentValue = true);
            await Reject(async () => db.Remove(await db.Set<RecordingAccessActivity>().SingleAsync()));
            await Reject(async () => db.Entry(await db.Set<RecordingAccessActivity>().SingleAsync()).Property(a => a.OccurredAt).CurrentValue = s.Factory.Clock.UtcNow.AddMinutes(1));
            await Reject(async () => db.Entry(await db.Set<RecordingAccessGrant>().SingleAsync()).Property(g => g.RevokedAt).CurrentValue = s.Factory.Clock.UtcNow);
            await history.ChangeAccessAsync(user, id, s.ContactId, false, false, default);
            await Reject(async () => db.Entry(await db.Set<RecordingAccessGrant>().SingleAsync()).Property(g => g.RevokedAt).CurrentValue = null);
            Assert.DoesNotContain((await history.ReadAccessAsync(user, id, default)).Contacts, c => c.CanWatch || c.CanDownload);
            var portal = await db.Users.SingleAsync(u => u.ClientContactId == s.ContactId);
            portal.PortalAccessEnabled = false; await db.SaveChangesAsync();
            Assert.False(Assert.Single((await history.ReadAccessAsync(user, id, default)).Contacts).Available);
            await Assert.ThrowsAsync<DomainValidationException>(() => history.ChangeAccessAsync(user, id, s.ContactId, true, false, default));
            return true;
        });
    }

    [Fact]
    public async Task Recording_access_migration_preserves_existing_ready_media_on_reversal_and_reapplication()
    {
        using var media = new RecordingMediaFixture();
        var bytes = await media.GenerateAsync();
        await using var s = await OfficeScenario.CreateAsync();
        var id = await SeedCompletedRecordingAsync(s, media.Root, bytes);
        Assert.True(await ProcessRecordingAsync(s, FinalizationOptions(media.Root)));
        await WithRecordingHistoryAsync(s, media.Root, async (history, db) =>
        {
            await history.ChangeAccessAsync(await RecordingUserAsync(db, s.MemberId), id, s.ContactId, true, true, default);
            var migrator = db.GetService<IMigrator>();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            try
            {
                await migrator.MigrateAsync("AddRecordingFinalizations");
                Assert.Equal(RecordingFinalizationState.Ready, (await db.Set<RecordingFinalization>().AsNoTracking().SingleAsync(r => r.Id == id)).State);
                Assert.Equal(RecordingCaptureState.AwaitingValidation, (await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(c => c.Id == id)).State);
                await migrator.MigrateAsync(); db.ChangeTracker.Clear();
                Assert.Equal(applied, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
                Assert.Empty(await db.Set<RecordingAccessGrant>().ToArrayAsync());
                Assert.Empty(await db.Set<RecordingAccessActivity>().ToArrayAsync());
                await using var stream = await history.OpenAsync(await RecordingUserAsync(db, s.MemberId), id, false, default);
                using var copy = new MemoryStream(); await stream.CopyToAsync(copy);
                Assert.Equal(bytes, copy.ToArray());
            }
            finally { await migrator.MigrateAsync(); }
            return true;
        });
    }
}

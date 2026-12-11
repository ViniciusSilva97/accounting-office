using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class RecordingHistoryService(AccountingOfficeDbContext db, IApplicationClock clock,
    IRecordingMediaStorage storage, IOptions<RecordingCaptureOptions> options) : IRecordingHistoryService
{
    private const int PageSize = 25;
    private sealed record Actor(ApplicationUser User, TeamMember? Member);

    public async Task<RecordingHistoryPage> ReadAsync(Guid userId, Guid? appointmentId, int page, CancellationToken ct)
    {
        if (page is < 0 or > 10000) throw new DomainValidationException("Página de gravações inválida.");
        var actor = await ActorAsync(userId, ct);
        var query = from capture in db.Set<AppointmentRecordingCapture>().AsNoTracking()
            join appointment in db.Set<Appointment>().AsNoTracking() on capture.AppointmentId equals appointment.Id
            join client in db.Clients.AsNoTracking() on capture.ClientId equals client.Id
            join conversation in db.SupportConversations.AsNoTracking() on appointment.ConversationId equals conversation.Id
            join job in db.Set<RecordingFinalization>().AsNoTracking() on capture.Id equals job.Id into jobs
            from job in jobs.DefaultIfEmpty()
            join removal in db.Set<RecordingRemoval>().AsNoTracking() on capture.Id equals removal.Id into removals
            from removal in removals.DefaultIfEmpty()
            where capture.OfficeId == actor.User.OfficeId && appointment.OfficeId == capture.OfficeId
                && appointment.ClientId == client.Id && client.OfficeId == capture.OfficeId
                && conversation.OfficeId == capture.OfficeId && conversation.ClientId == client.Id
                && (client.Status == ClientStatus.Active || client.Status == ClientStatus.Onboarding)
                && (appointmentId == null || capture.AppointmentId == appointmentId)
            select new { Capture = capture, Job = job, Removal = removal, client.LegalName, conversation.Subject };
        if (actor.Member is { } member)
        {
            if (member.Role != TeamRole.Admin)
                query = query.Where(row => db.ClientAssignments.Any(a => a.ClientId == row.Capture.ClientId
                    && a.UserId == member.Id && a.RevokedAt == null));
        }
        else
        {
            var client = await PortalClientAsync(actor, ct);
            query = query.Where(row => row.Removal == null && row.Capture.ClientId == client.Id && row.Job != null
                && row.Job.State == RecordingFinalizationState.Ready
                && db.Set<RecordingAccessGrant>().Any(g => g.RecordingId == row.Capture.Id
                    && g.ContactId == actor.User.ClientContactId && g.RevokedAt == null));
        }
        var rows = await query.OrderByDescending(row => row.Capture.StartedAt).ThenBy(row => row.Capture.Id)
            .Skip(page * PageSize).Take(PageSize + 1).ToArrayAsync(ct);
        var ids = rows.Take(PageSize).Select(row => row.Capture.Id).ToArray();
        RecordingAccessGrant[] grants = actor.Member is not null ? [] : await db.Set<RecordingAccessGrant>().AsNoTracking()
            .Where(g => ids.Contains(g.RecordingId) && g.ContactId == actor.User.ClientContactId && g.RevokedAt == null).ToArrayAsync(ct);
        var zone = OfficeTimeZoneResolver.Resolve(await db.Offices.Where(o => o.Id == actor.User.OfficeId).Select(o => o.Timezone).SingleAsync(ct));
        return new(rows.Take(PageSize).Select(row => Row(row.Capture, row.Job, row.LegalName, row.Subject,
            actor.Member is not null, grants.SingleOrDefault(g => g.RecordingId == row.Capture.Id), row.Removal,
            options.Value.CleanupEnabled && actor.Member?.Role == TeamRole.Admin)).ToArray(), page, rows.Length > PageSize)
            { TimeZone = zone };
    }

    public async Task<RecordingHistoryRow> ReadOneAsync(Guid userId, Guid recordingId, CancellationToken ct)
    {
        var actor = await ActorAsync(userId, ct);
        var (capture, job, client) = await RecordingAsync(actor, recordingId, ct);
        var removal = await db.Set<RecordingRemoval>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == recordingId, ct);
        if (actor.Member is null && removal is not null) throw new DomainAuthorizationException("A gravação foi retirada do acesso.");
        var grant = actor.Member is not null ? null : await db.Set<RecordingAccessGrant>().AsNoTracking()
            .SingleOrDefaultAsync(g => g.RecordingId == recordingId && g.ContactId == actor.User.ClientContactId && g.RevokedAt == null, ct);
        if (actor.Member is null && grant is null) throw new DomainAuthorizationException("Gravação não compartilhada com este contato.");
        var subject = await SubjectAsync(capture.AppointmentId, ct);
        return Row(capture, job, client.LegalName, subject, actor.Member is not null, grant, removal,
            options.Value.CleanupEnabled && actor.Member?.Role == TeamRole.Admin);
    }

    public async Task<RecordingAccessOverview> ReadAccessAsync(Guid userId, Guid recordingId, CancellationToken ct)
    {
        var actor = await ActorAsync(userId, ct);
        var (capture, job, client) = await RecordingAsync(actor, recordingId, ct);
        RequireOffice(actor);
        var eligible = await EligibleContactsAsync(client, ct);
        var grants = await db.Set<RecordingAccessGrant>().AsNoTracking()
            .Where(g => g.RecordingId == recordingId && g.RevokedAt == null).ToArrayAsync(ct);
        var subject = await SubjectAsync(capture.AppointmentId, ct);
        var removal = await db.Set<RecordingRemoval>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == recordingId, ct);
        return new(Row(capture, job, client.LegalName, subject, true, null, removal), client.Contacts
            .OrderBy(c => c.FullName).Select(c => new RecordingContactAccess(c.Id, c.FullName, eligible.Contains(c.Id),
                grants.Any(g => g.ContactId == c.Id && g.CanWatch), grants.Any(g => g.ContactId == c.Id && g.CanDownload))).ToArray());
    }

    public async Task ChangeAccessAsync(Guid userId, Guid recordingId, Guid contactId, bool canWatch, bool canDownload, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var key = $"recording-access:{recordingId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var actor = await ActorAsync(userId, ct);
        RequireOffice(actor);
        var (_, job, client) = await RecordingAsync(actor, recordingId, ct);
        await RequireRetainedAsync(recordingId, ct);
        RequireReady(job);
        if (!client.Contacts.Any(c => c.Id == contactId)) throw new DomainAuthorizationException("O contato não pertence a esta empresa.");
        if ((canWatch || canDownload) && !(await EligibleContactsAsync(client, ct)).Contains(contactId))
            throw new DomainValidationException("O contato precisa estar ativo e ter acesso ao portal.");
        var previous = await db.Set<RecordingAccessGrant>().SingleOrDefaultAsync(g => g.RecordingId == recordingId
            && g.ContactId == contactId && g.RevokedAt == null, ct);
        if (previous is not null)
        {
            if (previous.CanWatch == canWatch && previous.CanDownload == canDownload) return;
            previous.Revoke(actor.Member!.Id, clock.UtcNow);
            Audit(actor, recordingId, RecordingAccessActivityType.Revoked, previous.Id);
            // Persist revocation first to satisfy the unique active grant index, in this transaction.
            await db.SaveChangesAsync(ct);
        }
        if (canWatch || canDownload)
        {
            var grant = new RecordingAccessGrant(job!, contactId, actor.Member!.Id, canWatch, canDownload, clock.UtcNow);
            db.Add(grant); Audit(actor, recordingId, RecordingAccessActivityType.Granted, grant.Id);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task<Stream> OpenAsync(Guid userId, Guid recordingId, bool download, CancellationToken ct)
    {
        var actor = await ActorAsync(userId, ct);
        var (_, job, _) = await RecordingAsync(actor, recordingId, ct);
        RequireReady(job);
        await RequirePermissionAsync(actor, recordingId, download, ct);
        var stream = await storage.OpenVerifiedAsync(job!.Id, job.Attempts, job.SourceBytes, job.MediaHash!, ct);
        try
        {
            // Hashing can take time. Recheck current identity, portfolio and grant before returning any bytes.
            actor = await ActorAsync(userId, ct);
            await RecordingAsync(actor, recordingId, ct);
            await RequirePermissionAsync(actor, recordingId, download, ct);
            Audit(actor, recordingId, download ? RecordingAccessActivityType.DownloadRequested : RecordingAccessActivityType.PlaybackRequested);
            await db.SaveChangesAsync(ct);
            return stream;
        }
        catch { await stream.DisposeAsync(); throw; }
    }

    private async Task<Actor> ActorAsync(Guid id, CancellationToken ct)
    {
        if (!options.Value.HistoryEnabled) throw new DomainAuthorizationException("O histórico de gravações está desativado neste ambiente.");
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null || !user.EmailConfirmed || user.LockoutEnd > clock.UtcNow)
            throw new DomainAuthorizationException("Identidade indisponível.");
        if (user.UserKind == ApplicationUserKind.ClientContact && user.PortalAccessEnabled
            && user.ClientId is not null && user.ClientContactId is not null) return new(user, null);
        if (user.UserKind == ApplicationUserKind.OfficeMember && user.TeamMemberId is { } memberId)
        {
            var member = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(m => m.Id == memberId, ct);
            if (member is not null && member.IsActive && member.OfficeId == user.OfficeId
                && member.Role == user.Role && member.Role != TeamRole.Viewer) return new(user, member);
        }
        throw new DomainAuthorizationException("Identidade indisponível para acessar gravações.");
    }

    private async Task<Client> ClientAsync(Guid id, CancellationToken ct) =>
        await db.Clients.AsNoTracking().Include(c => c.Contacts).Include(c => c.Assignments).AsSplitQuery()
            .SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new DomainNotFoundException("Empresa não encontrada.");

    private async Task<Client> PortalClientAsync(Actor actor, CancellationToken ct)
    {
        var client = await ClientAsync(actor.User.ClientId!.Value, ct);
        if (client.OfficeId != actor.User.OfficeId || !Available(client)
            || !client.Contacts.Any(c => c.Id == actor.User.ClientContactId && c.IsActive))
            throw new DomainAuthorizationException("O acesso ao histórico desta empresa está indisponível.");
        if (!await db.Offices.AnyAsync(office => office.Id == client.OfficeId
                && office.IsActive && office.PortalMeetingsEnabled, ct))
        {
            throw new DomainAuthorizationException("As reuniões estão desativadas no portal deste escritório.");
        }

        return client;
    }

    private async Task<(AppointmentRecordingCapture Capture, RecordingFinalization? Job, Client Client)> RecordingAsync(Actor actor, Guid id, CancellationToken ct)
    {
        var capture = await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new DomainNotFoundException("Gravação não encontrada.");
        if (capture.OfficeId != actor.User.OfficeId) throw new DomainAuthorizationException("Acesso à gravação indisponível.");
        var client = actor.Member is null ? await PortalClientAsync(actor, ct) : await ClientAsync(capture.ClientId, ct);
        if (client.Id != capture.ClientId || client.OfficeId != capture.OfficeId || !Available(client))
            throw new DomainAuthorizationException("Acesso à gravação indisponível.");
        if (actor.Member is { } member) client.EnsureCanChange(member);
        var job = await db.Set<RecordingFinalization>().AsNoTracking().SingleOrDefaultAsync(j => j.Id == id, ct);
        return (capture, job, client);
    }

    private async Task RequirePermissionAsync(Actor actor, Guid id, bool download, CancellationToken ct)
    {
        await RequireRetainedAsync(id, ct);
        if (actor.Member is not null) return;
        if (!await db.Set<RecordingAccessGrant>().AsNoTracking().AnyAsync(g => g.RecordingId == id
            && g.ContactId == actor.User.ClientContactId && g.RevokedAt == null && (download ? g.CanDownload : g.CanWatch), ct))
            throw new DomainAuthorizationException("Esta permissão de acesso à gravação não está disponível.");
    }

    private async Task RequireRetainedAsync(Guid id, CancellationToken ct)
    {
        if (await db.Set<RecordingRemoval>().AsNoTracking().AnyAsync(r => r.Id == id, ct))
            throw new DomainAuthorizationException("Esta gravação foi retirada do acesso para remoção dos arquivos.");
    }

    private async Task<HashSet<Guid>> EligibleContactsAsync(Client client, CancellationToken ct)
    {
        var contacts = client.Contacts.Where(c => c.IsActive).Select(c => c.Id).ToArray();
        return (await db.Users.AsNoTracking().Where(u => u.OfficeId == client.OfficeId && u.ClientId == client.Id
            && u.UserKind == ApplicationUserKind.ClientContact && u.PortalAccessEnabled && u.EmailConfirmed
            && (u.LockoutEnd == null || u.LockoutEnd <= clock.UtcNow) && u.ClientContactId != null
            && contacts.Contains(u.ClientContactId.Value)).Select(u => u.ClientContactId!.Value).ToArrayAsync(ct)).ToHashSet();
    }

    private void Audit(Actor actor, Guid id, RecordingAccessActivityType type, Guid? grantId = null) =>
        db.Add(new RecordingAccessActivity(id, actor.Member?.Id, actor.Member is null ? actor.User.ClientContactId : null, type, clock.UtcNow, grantId));

    private Task<string> SubjectAsync(Guid appointmentId, CancellationToken ct) =>
        db.SupportConversations.Where(c => db.Set<Appointment>().Any(a => a.Id == appointmentId && a.ConversationId == c.Id))
            .Select(c => c.Subject).SingleAsync(ct);

    private static void RequireOffice(Actor actor)
    {
        if (actor.Member is null) throw new DomainAuthorizationException("Somente o escritório pode gerenciar o acesso à gravação.");
    }
    private static bool Available(Client client) => client.Status is ClientStatus.Active or ClientStatus.Onboarding;
    private static void RequireReady(RecordingFinalization? job)
    {
        if (job is null || job.State != RecordingFinalizationState.Ready || job.MediaHash is null
            || job.ValidationPolicy != RecordingFinalization.CurrentValidationPolicy)
            throw new DomainConflictException("A gravação ainda não possui mídia validada disponível.");
    }
    private static RecordingHistoryRow Row(AppointmentRecordingCapture capture, RecordingFinalization? job,
        string client, string subject, bool office, RecordingAccessGrant? grant, RecordingRemoval? removal = null, bool admin = false)
    {
        var ready = removal is null && job?.State == RecordingFinalizationState.Ready && job.ValidationPolicy == RecordingFinalization.CurrentValidationPolicy;
        return new(capture.Id, capture.AppointmentId, client, subject, capture.StartedAt,
            removal is null ? job?.State.ToString() ?? capture.State.ToString() : removal.RemovedAt is null ? "RemovalPending" : "Removed", job?.DurationMilliseconds ?? 0,
            ready && (office || grant?.CanWatch == true), ready && (office || grant?.CanDownload == true), office && ready)
            { CanRemove = admin && removal is null && RecordingRemoval.CanRemove(capture, job) };
    }
}

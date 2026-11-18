using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class RecordingRetentionService(AccountingOfficeDbContext db, IApplicationClock clock,
    IRecordingHistoryService history, RecordingCleanupStorage storage, IOptions<RecordingCaptureOptions> options) : IRecordingRetentionService
{
    public async Task RequestRemovalAsync(Guid userId, Guid recordingId, bool confirmed, CancellationToken ct)
    {
        if (!options.Value.CleanupEnabled) throw new DomainValidationException("A remoção de gravações está desativada neste ambiente.");
        if (!confirmed) throw new DomainValidationException("Confirme a exclusão permanente dos arquivos desta gravação.");
        await history.ReadOneAsync(userId, recordingId, ct); // Reuse current identity/company/portfolio authorization, never the live-room gate.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, ct);
        await RecordingQuota.AcquireAsync(db, user.OfficeId, ct);
        var key = $"recording-access:{recordingId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        // Revalidate after waiting for locks, including the role in the persisted team identity.
        await history.ReadOneAsync(userId, recordingId, ct);
        user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId, ct);
        if (user.UserKind != ApplicationUserKind.OfficeMember || user.Role != TeamRole.Admin
            || !await db.TeamMembers.AnyAsync(m => m.Id == user.TeamMemberId && m.OfficeId == user.OfficeId && m.IsActive && m.Role == TeamRole.Admin, ct))
            throw new DomainAuthorizationException("Somente um administrador ativo pode remover gravações.");
        await QueueAsync(recordingId, user.TeamMemberId, 0, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        if (!options.Value.CleanupEnabled) return false;
        await QueueExpiredAsync(ct);
        var now = clock.UtcNow;
        var ids = await db.Set<RecordingRemoval>().AsNoTracking().Where(r => r.RemovedAt == null && r.NextAttemptAt <= now)
            .OrderBy(r => r.NextAttemptAt).ThenBy(r => r.Id).Take(16).Select(r => r.Id).ToArrayAsync(ct);
        foreach (var id in ids)
        {
            await using var processing = await RecordingFinalizationLock.TryAcquireAsync(db.Database.GetConnectionString()!, id, ct);
            if (processing is null) continue;
            var removal = await db.Set<RecordingRemoval>().SingleAsync(r => r.Id == id, ct);
            await db.Entry(removal).ReloadAsync(ct);
            if (removal.RemovedAt is not null || removal.NextAttemptAt > clock.UtcNow) continue;
            try
            {
                using var lease = storage.TryExclusive(id);
                if (lease is null) { await DeferAsync(removal, RecordingRemovalFailure.InUse, ct); return true; }
                await processing.CheckAsync(ct);
                ct.ThrowIfCancellationRequested();
                storage.RemoveFiles(id);
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                await RecordingQuota.AcquireAsync(db, removal.OfficeId, ct);
                await processing.CheckAsync(ct);
                await db.Entry(removal).ReloadAsync(ct);
                if (removal.RemovedAt is null) { removal.Complete(clock.UtcNow); await db.SaveChangesAsync(ct); }
                await transaction.CommitAsync(ct);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { await DeferAsync(removal, RecordingRemovalFailure.Storage, ct); }
            return true;
        }
        return false;
    }

    private async Task QueueAsync(Guid id, Guid? memberId, int days, CancellationToken ct)
    {
        if (await db.Set<RecordingRemoval>().AnyAsync(r => r.Id == id, ct)) return;
        var capture = await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(c => c.Id == id, ct);
        var job = await db.Set<RecordingFinalization>().AsNoTracking().SingleOrDefaultAsync(j => j.Id == id, ct);
        if (memberId is null && (!RecordingRemoval.CanRemove(capture, job)
            || (job?.FinishedAt ?? capture.InterruptedAt) > clock.UtcNow.AddDays(-days))) return;
        db.Add(new RecordingRemoval(capture, job, memberId, days, clock.UtcNow));
        await db.SaveChangesAsync(ct);
    }

    private async Task QueueExpiredAsync(CancellationToken ct)
    {
        if (!options.Value.AutomaticRetentionEnabled) return;
        var cutoff = clock.UtcNow.AddDays(-options.Value.RetentionDays);
        var ids = await db.Set<AppointmentRecordingCapture>().AsNoTracking()
            .Where(c => c.State == RecordingCaptureState.Interrupted && c.InterruptedAt <= cutoff
                || db.Set<RecordingFinalization>().Any(j => j.Id == c.Id && j.FinishedAt <= cutoff
                    && (j.State == RecordingFinalizationState.Ready || j.State == RecordingFinalizationState.Failed)))
            .Where(c => !db.Set<RecordingRemoval>().Any(r => r.Id == c.Id)).OrderBy(c => c.StartedAt).ThenBy(c => c.Id)
            .Take(16).Select(c => new { c.Id, c.OfficeId }).ToArrayAsync(ct);
        foreach (var row in ids)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await RecordingQuota.AcquireAsync(db, row.OfficeId, ct);
            var key = $"recording-access:{row.Id:N}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            await QueueAsync(row.Id, null, options.Value.RetentionDays, ct);
            await transaction.CommitAsync(ct);
        }
    }

    private async Task DeferAsync(RecordingRemoval removal, RecordingRemovalFailure failure, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RecordingQuota.AcquireAsync(db, removal.OfficeId, ct);
        await db.Entry(removal).ReloadAsync(ct);
        if (removal.RemovedAt is null) { removal.Defer(failure, clock.UtcNow); await db.SaveChangesAsync(ct); }
        await transaction.CommitAsync(ct);
    }
}

using System.ComponentModel;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class RecordingFinalizationService(AccountingOfficeDbContext db, IApplicationClock clock,
    RecordingFinalizationStorage storage, IRecordingMediaValidator validator, IOptions<RecordingCaptureOptions> options)
{
    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled || !options.Value.FinalizationEnabled) return false;
        var now = clock.UtcNow;
        // Missing jobs are recoverable from immutable completed uploads, including pre-migration captures.
        var candidates = await db.Set<AppointmentRecordingCapture>().AsNoTracking()
            .Where(c => c.State == RecordingCaptureState.AwaitingValidation)
            .Where(c => !db.Set<RecordingRemoval>().Any(r => r.Id == c.Id))
            .Where(c => !db.Set<RecordingFinalization>().Any(j => j.Id == c.Id
                && (j.State == RecordingFinalizationState.Ready || j.State == RecordingFinalizationState.Failed
                    || (j.State == RecordingFinalizationState.Pending && j.NextAttemptAt > now))))
            .OrderBy(c => c.CompletedAt).ThenBy(c => c.Id).Take(16).Select(c => c.Id).ToArrayAsync(ct);
        foreach (var id in candidates)
        {
            await using var lease = await RecordingFinalizationLock.TryAcquireAsync(db.Database.GetConnectionString()!, id, ct);
            if (lease is null) continue;
            using var storageLease = storage.ReadLease(id);
            var job = await ClaimAsync(id, ct);
            if (job is null) return true;
            var attempt = job.Attempts;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(options.Value.ValidationTimeoutSeconds));
            try
            {
                if (job.ValidationPolicy != RecordingFinalization.CurrentValidationPolicy)
                    throw new InvalidRecordingMediaException();
                var receipts = await db.Set<AppointmentRecordingChunk>().AsNoTracking()
                    .Where(c => c.CaptureId == id).OrderBy(c => c.Sequence).ToArrayAsync(deadline.Token);
                var hash = await storage.AssembleAsync(job, attempt, receipts, deadline.Token);
                var inspection = await validator.ValidateAsync(storage.PathFor(id, attempt, false), job.MaximumDurationMilliseconds, deadline.Token);
                await storage.VerifyStagedAsync(job, attempt, hash, deadline.Token);
                await CompleteAttemptAsync(job, attempt, hash, inspection, lease, deadline.Token);
            }
            catch (InvalidRecordingMediaException)
            { await FailAsync(job, attempt, RecordingFinalizationFailure.InvalidMedia, false, ct); }
            catch (DomainException)
            { await FailAsync(job, attempt, RecordingFinalizationFailure.InvalidMedia, false, ct); }
            catch (TimeoutException)
            { await FailAsync(job, attempt, RecordingFinalizationFailure.Timeout, true, ct); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            { await FailAsync(job, attempt, RecordingFinalizationFailure.Timeout, true, ct); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
            { await FailAsync(job, attempt, RecordingFinalizationFailure.Storage, true, ct); }
            finally
            {
                // Never remove promoted media here: the DB commit may have succeeded before a connection error.
                // A later lock owner removes unreferenced attempts before retrying, without touching upload chunks.
                storage.DeleteTemporary(id, attempt);
            }
            return true;
        }
        return false;
    }

    private async Task<RecordingFinalization?> ClaimAsync(Guid id, CancellationToken ct)
    {
        var source = await db.Set<AppointmentRecordingCapture>().AsNoTracking().SingleAsync(c => c.Id == id, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RecordingQuota.AcquireAsync(db, source.OfficeId, ct);
        if (await db.Set<RecordingRemoval>().AnyAsync(r => r.Id == id, ct)) return null;
        var job = await db.Set<RecordingFinalization>().SingleOrDefaultAsync(j => j.Id == id, ct);
        if (job is null) { job = new(source, clock.UtcNow); db.Add(job); }
        else await db.Entry(job).ReloadAsync(ct);
        if (job.State is RecordingFinalizationState.Ready or RecordingFinalizationState.Failed
            || (job.State == RecordingFinalizationState.Pending && job.NextAttemptAt > clock.UtcNow)) return null;

        storage.CleanupOrphans(id);
        if (job.Attempts >= RecordingFinalization.MaximumAttempts)
        {
            job.Exhaust(clock.UtcNow);
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return null;
        }
        var reserved = await RecordingQuota.ReservedAsync(db, source.OfficeId, options.Value.MaximumRecordingBytes, ct);
        if (job.SourceBytes > options.Value.OfficeQuotaBytes - reserved)
        {
            job.DeferForQuota(clock.UtcNow);
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return null;
        }
        job.Begin(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return job;
    }

    private async Task CompleteAttemptAsync(RecordingFinalization job, int attempt, string hash,
        RecordingMediaInspection inspection, RecordingFinalizationLock lease, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RecordingQuota.AcquireAsync(db, job.OfficeId, ct);
        await lease.CheckAsync(ct);
        await db.Entry(job).ReloadAsync(ct);
        job.Ready(attempt, hash, inspection.DurationMilliseconds, inspection.VideoFrames, inspection.AudioFrames, inspection.DecoderBuildHash, clock.UtcNow);
        storage.Promote(job.Id, attempt);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task FailAsync(RecordingFinalization job, int attempt, RecordingFinalizationFailure failure, bool retry, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RecordingQuota.AcquireAsync(db, job.OfficeId, ct);
        await db.Entry(job).ReloadAsync(ct);
        if (job.State == RecordingFinalizationState.Processing && job.Attempts == attempt)
        {
            job.Fail(attempt, failure, retry, clock.UtcNow);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        if (job.State == RecordingFinalizationState.Failed && job.Attempts == attempt)
            storage.CleanupOrphans(job.Id);
    }
}

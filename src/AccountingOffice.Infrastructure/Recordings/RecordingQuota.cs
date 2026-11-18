using AccountingOffice.Domain.Appointments;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Recordings;

internal static class RecordingQuota
{
    public static Task AcquireAsync(AccountingOfficeDbContext db, Guid office, CancellationToken ct)
    {
        // Keep this exact existing key: quota is shared by capture and finalization writers.
        var key = $"recording-quota:{office:N}";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public static async Task<long> ReservedAsync(AccountingOfficeDbContext db, Guid office, long maximumRecordingBytes, CancellationToken ct)
    {
        var captures = await db.Set<AppointmentRecordingCapture>().AsNoTracking().Where(c => c.OfficeId == office)
            .Where(c => !db.Set<RecordingRemoval>().Any(r => r.Id == c.Id && r.RemovedAt != null))
            .Select(c => new { c.State, c.Bytes }).ToArrayAsync(ct);
        var uploads = captures.Sum(c => c.State is RecordingCaptureState.Capturing or RecordingCaptureState.Closing
            ? Math.Max(maximumRecordingBytes, c.Bytes + RecordingCaptureOptions.MaximumChunkBytes)
            : c.Bytes + (c.State == RecordingCaptureState.Interrupted ? RecordingCaptureOptions.MaximumChunkBytes : 0));
        var processing = await db.Set<RecordingFinalization>().Where(j => j.OfficeId == office)
            .Where(j => !db.Set<RecordingRemoval>().Any(r => r.Id == j.Id && r.RemovedAt != null))
            .SumAsync(j => (long?)j.ReservedBytes, ct) ?? 0;
        return checked(uploads + processing);
    }
}

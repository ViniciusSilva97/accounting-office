using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

internal static class FiscalRoutineLock
{
    // This key is a concurrency contract shared by every writer and deadline worker.
    // Keep the format stable; acquiring it requires the caller's explicit transaction.
    public static Task AcquireAsync(AccountingOfficeDbContext db, Guid clientId, DateOnly period, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("O bloqueio fiscal exige uma transação ativa.");
        var key = FormattableString.Invariant($"fiscal-routine:{clientId:D}:{period.DayNumber}");
        return db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}

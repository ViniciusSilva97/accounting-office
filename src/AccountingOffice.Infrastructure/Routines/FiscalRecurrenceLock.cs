using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

internal static class FiscalRecurrenceLock
{
    internal static Task AcquireAsync(AccountingOfficeDbContext db, Guid clientId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A trava de recorrência exige transação explícita.");
        var key = $"fiscal-recurrence:{clientId:D}";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}

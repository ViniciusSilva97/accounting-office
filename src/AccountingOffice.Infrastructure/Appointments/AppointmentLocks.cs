using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Appointments;

internal static class AppointmentLocks
{
    public static Task ForRequestAsync(AccountingOfficeDbContext db, Guid id, CancellationToken ct) =>
        AcquireAsync(db, $"appointment:{id:D}", ct);
    public static Task ForAssigneeAsync(AccountingOfficeDbContext db, Guid id, CancellationToken ct) =>
        AcquireAsync(db, $"appointment-calendar:{id:D}", ct);

    private static Task AcquireAsync(AccountingOfficeDbContext db, string key, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A reserva de agenda exige uma transação ativa.");
        return db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}

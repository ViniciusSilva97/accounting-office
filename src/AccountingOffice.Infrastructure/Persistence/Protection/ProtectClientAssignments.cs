using AccountingOffice.Domain.Clients;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectClientAssignments(ChangeTracker tracker)
    {
        var invalid = tracker.Entries<ClientAssignment>().Any(entry =>
            entry.State == EntityState.Deleted ||
            (entry.State == EntityState.Modified &&
                (entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(ClientAssignment.RevokedAt)) is not null
                 || entry.CurrentValues.GetValue<DateTimeOffset?>(nameof(ClientAssignment.RevokedAt)) is null
                 || entry.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(ClientAssignment.RevokedAt)))));
        if (invalid) throw new InvalidOperationException("O histórico de atribuições não pode ser alterado ou excluído.");
    }
}

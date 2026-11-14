using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    public static void ProtectFiscalRoutineEvidence(ChangeTracker tracker)
    {
        var invalid = tracker.Entries<FiscalRoutineEvidence>().Any(entry =>
            entry.State == EntityState.Deleted || (entry.State == EntityState.Modified &&
                (entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(FiscalRoutineEvidence.RemovedAt)) is not null
                || entry.OriginalValues.GetValue<Guid?>(nameof(FiscalRoutineEvidence.RemovedById)) is not null
                || entry.CurrentValues.GetValue<DateTimeOffset?>(nameof(FiscalRoutineEvidence.RemovedAt)) is null
                || entry.CurrentValues.GetValue<Guid?>(nameof(FiscalRoutineEvidence.RemovedById)) is null
                || entry.Properties.Any(property => property.IsModified && property.Metadata.Name
                    is not (nameof(FiscalRoutineEvidence.RemovedAt) or nameof(FiscalRoutineEvidence.RemovedById))))));
        if (invalid) throw new InvalidOperationException("O histórico de evidências não pode ser alterado ou excluído.");
    }
}

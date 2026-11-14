using AccountingOffice.Domain.Support;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectSupportConversationEntries(ChangeTracker tracker)
    {
        var invalidEntry = tracker.Entries<SupportConversationEntry>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "O histórico de atendimentos não pode ser alterado ou excluído.");
        }
    }
}

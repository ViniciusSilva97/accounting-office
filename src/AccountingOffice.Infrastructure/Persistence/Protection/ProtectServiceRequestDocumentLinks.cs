using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectServiceRequestDocumentLinks(ChangeTracker tracker)
    {
        var invalidEntry = tracker.Entries<ServiceRequestDocumentLink>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && !IsValidDocumentUnlink(entry)));
        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "O histórico de vínculos entre solicitações e documentos não pode ser alterado ou excluído.");
        }
    }

    private static bool IsValidDocumentUnlink(
        Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<ServiceRequestDocumentLink> entry)
    {
        if (entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(ServiceRequestDocumentLink.UnlinkedAt))
                is not null
            || entry.CurrentValues.GetValue<DateTimeOffset?>(nameof(ServiceRequestDocumentLink.UnlinkedAt))
                is null)
        {
            return false;
        }

        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(ServiceRequestDocumentLink.UnlinkedAt),
            nameof(ServiceRequestDocumentLink.UnlinkedByKind),
            nameof(ServiceRequestDocumentLink.UnlinkedByActorId),
        };
        return entry.Properties.All(property => !property.IsModified || allowed.Contains(property.Metadata.Name));
    }
}

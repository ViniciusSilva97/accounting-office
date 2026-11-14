using AccountingOffice.Domain.BusinessFiles;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Protection;

internal static partial class HistoryProtections
{
    internal static void ProtectBusinessFileHistory(ChangeTracker tracker)
    {
        var invalidFile = tracker.Entries<BusinessFile>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && new[]
                    {
                        nameof(BusinessFile.OfficeId),
                        nameof(BusinessFile.ClientId),
                        nameof(BusinessFile.UploadedByKind),
                        nameof(BusinessFile.UploadedById),
                        nameof(BusinessFile.StorageKey),
                        nameof(BusinessFile.OriginalFileName),
                        nameof(BusinessFile.ContentType),
                        nameof(BusinessFile.SizeBytes),
                        nameof(BusinessFile.Sha256),
                        nameof(BusinessFile.CreatedAt),
                    }.Any(property =>
                    {
                        var propertyEntry = entry.Property(property);
                        return propertyEntry.IsModified
                            && !object.Equals(
                                propertyEntry.OriginalValue,
                                propertyEntry.CurrentValue);
                    })));
        var invalidFinding = tracker.Entries<BusinessFileFinding>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && entry.Properties.Any(property =>
                        property.IsModified
                        && !object.Equals(
                            property.OriginalValue,
                            property.CurrentValue))));
        var invalidArtifact = tracker.Entries<BusinessFileArtifact>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && entry.Properties.Any(property =>
                        property.IsModified
                        && !object.Equals(
                            property.OriginalValue,
                            property.CurrentValue))));
        var invalidReference = tracker.Entries<BusinessFileReference>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && entry.Properties.Any(property =>
                        property.IsModified
                        && !object.Equals(
                            property.OriginalValue,
                            property.CurrentValue))));
        if (invalidFile is not null
            || invalidFinding is not null
            || invalidArtifact is not null
            || invalidReference is not null)
        {
            throw new InvalidOperationException(
                "Originais, achados, referências e artefatos de análises não podem ser alterados ou excluídos.");
        }
    }
}

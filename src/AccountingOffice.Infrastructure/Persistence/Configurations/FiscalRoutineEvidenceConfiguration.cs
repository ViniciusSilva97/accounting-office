using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalRoutineEvidenceConfiguration : IEntityTypeConfiguration<FiscalRoutineEvidence>
{
    public void Configure(EntityTypeBuilder<FiscalRoutineEvidence> evidence)
    {
        evidence.ToTable("fiscal_routine_evidence");
        evidence.HasKey(item => item.Id);
        evidence.HasIndex(item => new { item.RoutineId, item.VersionId }).IsUnique().HasFilter("\"RemovedAt\" IS NULL");
        evidence.HasIndex(item => new { item.RoutineId, item.RecordedAt, item.Id });
        evidence.HasOne<FiscalRoutine>().WithMany().HasForeignKey(item => item.RoutineId).OnDelete(DeleteBehavior.Restrict);
        evidence.HasOne<ClientDocumentVersion>().WithMany().HasForeignKey(item => item.VersionId).OnDelete(DeleteBehavior.Restrict);
        evidence.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
        evidence.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RemovedById).OnDelete(DeleteBehavior.Restrict);
    }
}

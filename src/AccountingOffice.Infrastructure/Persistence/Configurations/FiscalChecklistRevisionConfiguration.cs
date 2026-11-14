using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalChecklistRevisionConfiguration : IEntityTypeConfiguration<FiscalChecklistRevision>
{
    public void Configure(EntityTypeBuilder<FiscalChecklistRevision> revision)
    {
        revision.ToTable("fiscal_checklist_revisions");
        revision.HasKey(item => item.Id);
        revision.Property(item => item.ReviewTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        revision.Property(item => item.PendingTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        revision.Property(item => item.ReleaseTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        revision.HasIndex(item => new { item.OfficeId, item.Revision }).IsUnique();
        revision.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
    }
}

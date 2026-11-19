using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalTemplateRevisionConfiguration : IEntityTypeConfiguration<FiscalTemplateRevision>
{
    public void Configure(EntityTypeBuilder<FiscalTemplateRevision> builder)
    {
        builder.ToTable("fiscal_template_revisions");
        builder.HasKey(row => row.Id);
        builder.HasAlternateKey(row => new { row.OfficeId, row.Id });
        foreach (var property in new[] { nameof(FiscalTemplateRevision.Name), nameof(FiscalTemplateRevision.Service),
            nameof(FiscalTemplateRevision.Profile), nameof(FiscalTemplateRevision.ReviewTitle),
            nameof(FiscalTemplateRevision.PendingTitle), nameof(FiscalTemplateRevision.ReleaseTitle) })
            builder.Property<string>(property).HasMaxLength(120).IsRequired();
        builder.HasIndex(row => new { row.OfficeId, row.TemplateId, row.Revision }).IsUnique();
        builder.HasIndex(row => new { row.OfficeId, row.TemplateId, row.EffectiveFrom }).IsUnique();
        builder.HasOne<Office>().WithMany().HasForeignKey(row => row.OfficeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.RecordedById).OnDelete(DeleteBehavior.Restrict);
    }
}

using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class OfficeConfiguration : IEntityTypeConfiguration<Office>
{
    public void Configure(EntityTypeBuilder<Office> builder)
    {
        builder.ToTable("offices");
        builder.Property(item => item.FiscalReviewTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        builder.Property(item => item.FiscalPendingTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        builder.Property(item => item.FiscalReleaseTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        builder.HasKey(item => item.Id);
        builder.Property(item => item.PortalRequestsEnabled).HasDefaultValue(true);
        builder.Property(item => item.PortalRequestOpeningEnabled).HasDefaultValue(true);
        builder.Property(item => item.PortalFileUploadEnabled).HasDefaultValue(true);
        builder.Property(item => item.PortalDocumentsEnabled).HasDefaultValue(true);
        builder.Property(item => item.PortalConversationsEnabled).HasDefaultValue(true);
        builder.Property(item => item.PortalMeetingsEnabled).HasDefaultValue(true);
        builder.Property(item => item.LegalName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.TradeName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.TaxId).HasMaxLength(14).IsRequired();
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.Phone).HasMaxLength(30).IsRequired();
        builder.Property(item => item.Timezone).HasMaxLength(64).IsRequired();
        builder.HasIndex(item => item.TaxId).IsUnique();
        }
}

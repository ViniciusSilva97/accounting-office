using AccountingOffice.Domain.BusinessFiles;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class BusinessFileArtifactConfiguration : IEntityTypeConfiguration<BusinessFileArtifact>
{
    public void Configure(EntityTypeBuilder<BusinessFileArtifact> builder)
    {
        builder.ToTable("business_file_artifacts");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.FileName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.Sha256).HasMaxLength(64).IsRequired();
        builder.HasOne<BusinessFileAnalysis>().WithMany()
            .HasForeignKey(item => item.AnalysisId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => item.StorageKey).IsUnique();
        builder.HasIndex(item => new { item.BusinessFileId, item.CreatedAt });
        }
}

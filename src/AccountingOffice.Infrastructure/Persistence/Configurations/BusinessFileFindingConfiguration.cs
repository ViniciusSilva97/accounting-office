using AccountingOffice.Domain.BusinessFiles;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class BusinessFileFindingConfiguration : IEntityTypeConfiguration<BusinessFileFinding>
{
    public void Configure(EntityTypeBuilder<BusinessFileFinding> builder)
    {
        builder.ToTable("business_file_findings");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Code).HasMaxLength(80).IsRequired();
        builder.Property(item => item.Severity)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.Message).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.Location).HasMaxLength(500);
        builder.Property(item => item.Suggestion).HasMaxLength(2000);
        builder.HasIndex(item => new { item.AnalysisId, item.Severity, item.Code });
        }
}

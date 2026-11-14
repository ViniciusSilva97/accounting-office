using AccountingOffice.Domain.BusinessFiles;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class BusinessFileAnalysisConfiguration : IEntityTypeConfiguration<BusinessFileAnalysis>
{
    public void Configure(EntityTypeBuilder<BusinessFileAnalysis> builder)
    {
        builder.ToTable("business_file_analyses");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.HandlerName).HasMaxLength(120).IsRequired();
        builder.Property(item => item.HandlerVersion).HasMaxLength(40).IsRequired();
        builder.Property(item => item.Status)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.FailureSummary).HasMaxLength(1000);
        builder.HasMany(item => item.Findings).WithOne()
            .HasForeignKey(item => item.AnalysisId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Findings)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.BusinessFileId, item.StartedAt });
        }
}

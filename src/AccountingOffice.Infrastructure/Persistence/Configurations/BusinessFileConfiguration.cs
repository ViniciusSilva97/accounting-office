using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class BusinessFileConfiguration : IEntityTypeConfiguration<BusinessFile>
{
    public void Configure(EntityTypeBuilder<BusinessFile> builder)
    {
        builder.ToTable("business_files");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.UploadedByKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Status)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.DetectedFormat).HasMaxLength(80);
        builder.Property(item => item.DetectedLayoutVersion).HasMaxLength(40);
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Analyses).WithOne()
            .HasForeignKey(item => item.BusinessFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Analyses)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(item => item.Artifacts).WithOne()
            .HasForeignKey(item => item.BusinessFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Artifacts)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(item => item.References).WithOne()
            .HasForeignKey(item => item.BusinessFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.References)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => item.StorageKey).IsUnique();
        builder.HasIndex(item => new { item.OfficeId, item.ClientId, item.Sha256 }).IsUnique();
        builder.HasIndex(item => new { item.ClientId, item.Status, item.UpdatedAt });
        }
}

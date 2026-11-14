using AccountingOffice.Domain.BusinessFiles;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class BusinessFileReferenceConfiguration : IEntityTypeConfiguration<BusinessFileReference>
{
    public void Configure(EntityTypeBuilder<BusinessFileReference> builder)
    {
        builder.ToTable("business_file_references");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Scheme).HasMaxLength(40).IsRequired();
        builder.Property(item => item.ValueHash).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Role)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.HasIndex(item => new
            {
                item.BusinessFileId,
                item.Scheme,
                item.ValueHash,
                item.Role,
            })
            .IsUnique();
        builder.HasIndex(item => new { item.Scheme, item.ValueHash, item.Role });
        }
}

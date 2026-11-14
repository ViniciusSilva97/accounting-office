using AccountingOffice.Domain.Documents;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ClientDocumentVersionConfiguration : IEntityTypeConfiguration<ClientDocumentVersion>
{
    public void Configure(EntityTypeBuilder<ClientDocumentVersion> builder)
    {
        builder.ToTable("client_document_versions");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(item => item.UploadedByKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => item.StorageKey).IsUnique();
        builder.HasIndex(item => new { item.DocumentId, item.Number }).IsUnique();
        }
}

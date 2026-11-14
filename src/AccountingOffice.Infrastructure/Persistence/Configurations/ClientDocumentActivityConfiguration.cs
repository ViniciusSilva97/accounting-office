using AccountingOffice.Domain.Documents;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ClientDocumentActivityConfiguration : IEntityTypeConfiguration<ClientDocumentActivity>
{
    public void Configure(EntityTypeBuilder<ClientDocumentActivity> builder)
    {
        builder.ToTable("client_document_activities");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ActorKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.PreviousStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.CurrentStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => new { item.DocumentId, item.OccurredAt });
        }
}

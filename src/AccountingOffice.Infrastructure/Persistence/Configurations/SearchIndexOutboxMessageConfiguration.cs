using AccountingOffice.Infrastructure.Search;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class SearchIndexOutboxMessageConfiguration : IEntityTypeConfiguration<SearchIndexOutboxMessage>
{
    public void Configure(EntityTypeBuilder<SearchIndexOutboxMessage> builder)
    {
        builder.ToTable("search_index_outbox");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.EntityType)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.LastError).HasMaxLength(1000);
        builder.HasIndex(item => new { item.ProcessedAt, item.NextAttemptAt, item.OccurredAt });
        builder.HasIndex(item => new { item.EntityType, item.EntityId, item.OccurredAt });
        }
}

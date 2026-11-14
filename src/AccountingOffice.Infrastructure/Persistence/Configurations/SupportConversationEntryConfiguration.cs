using AccountingOffice.Domain.Support;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class SupportConversationEntryConfiguration : IEntityTypeConfiguration<SupportConversationEntry>
{
    public void Configure(EntityTypeBuilder<SupportConversationEntry> builder)
    {
        builder.ToTable("support_conversation_entries");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ActorKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.PreviousStatus)
            .HasConversion<string>().HasMaxLength(20);
        builder.Property(item => item.CurrentStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Message).HasMaxLength(4000);
        builder.HasIndex(item => new { item.ConversationId, item.OccurredAt });
        }
}

using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PortalMessageReadConfiguration : IEntityTypeConfiguration<PortalMessageRead>
{
    public void Configure(EntityTypeBuilder<PortalMessageRead> read)
    {
        read.ToTable("portal_message_reads");
        read.HasKey(item => new { item.UserId, item.EntryId });
        read.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
        read.HasOne<SupportConversationEntry>().WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
    }
}

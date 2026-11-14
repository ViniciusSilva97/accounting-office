using AccountingOffice.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class LiveMessageReceiptConfiguration : IEntityTypeConfiguration<LiveMessageReceipt>
{
    public void Configure(EntityTypeBuilder<LiveMessageReceipt> receipt)
    {
        receipt.ToTable("live_message_receipts");
        receipt.HasKey(item => item.Id);
        receipt.Property(item => item.MessageHash).HasMaxLength(64).IsRequired();
        receipt.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

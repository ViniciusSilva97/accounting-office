using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalPendingItemConfiguration : IEntityTypeConfiguration<FiscalPendingItem>
{
    public void Configure(EntityTypeBuilder<FiscalPendingItem> pending)
    {
        pending.ToTable("fiscal_pending_items");
        pending.HasKey(item => item.Id);
        pending.Property(item => item.Title).HasMaxLength(FiscalPendingItem.MaxTitleLength).IsRequired();
        pending.HasOne<FiscalRoutine>().WithMany().HasForeignKey(item => item.RoutineId).OnDelete(DeleteBehavior.Restrict);
    }
}

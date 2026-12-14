using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalDeliveryConfiguration : IEntityTypeConfiguration<FiscalDelivery>
{
    public void Configure(EntityTypeBuilder<FiscalDelivery> delivery)
    {
        delivery.ToTable("fiscal_deliveries", table => table.HasCheckConstraint("CK_fiscal_deliveries_channel",
            "\"Channel\" IN ('InPerson', 'Message', 'Email')"));
        delivery.HasKey(item => item.Id);
        delivery.HasIndex(item => new { item.RoutineId, item.VersionId }).IsUnique();
        delivery.Property(item => item.Recipient).HasMaxLength(180).IsRequired();
        delivery.Property(item => item.Channel).HasConversion<string>().HasMaxLength(20);
        delivery.Property(item => item.Reference).HasMaxLength(500);
        delivery.HasOne<FiscalRoutine>().WithMany().HasForeignKey(item => item.RoutineId).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<ClientDocumentVersion>().WithMany().HasForeignKey(item => item.VersionId).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
    }
}

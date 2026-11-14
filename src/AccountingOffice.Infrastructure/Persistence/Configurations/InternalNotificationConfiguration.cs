using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class InternalNotificationConfiguration : IEntityTypeConfiguration<InternalNotification>
{
    public void Configure(EntityTypeBuilder<InternalNotification> builder)
    {
        builder.ToTable("internal_notifications");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecipientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new
        {
            item.OfficeId,
            item.RecipientId,
            item.ReadAt,
            item.CreatedAt,
        });
        builder.HasIndex(item => new { item.ClientId, item.CreatedAt });
        builder.HasIndex(item => new { item.OfficeId, item.RecipientId, item.ReferenceId, item.Type, item.FiscalDueDate })
            .IsUnique().HasDatabaseName("IX_internal_notifications_fiscal_deadline")
            .HasFilter("\"FiscalDueDate\" IS NOT NULL");
        }
}

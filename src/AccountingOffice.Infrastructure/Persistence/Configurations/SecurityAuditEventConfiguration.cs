using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class SecurityAuditEventConfiguration : IEntityTypeConfiguration<SecurityAuditEvent>
{
    public void Configure(EntityTypeBuilder<SecurityAuditEvent> builder)
    {
        builder.ToTable("security_audit_events");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Action).HasMaxLength(100).IsRequired();
        builder.Property(item => item.MetadataJson).HasColumnType("jsonb").IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.OfficeId, item.Action, item.OccurredAt });
        builder.HasIndex(item => new { item.UserId, item.OccurredAt });
        }
}

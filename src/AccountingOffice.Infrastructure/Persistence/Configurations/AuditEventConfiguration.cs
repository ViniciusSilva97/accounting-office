using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("audit_events");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Action).HasMaxLength(100).IsRequired();
        builder.Property(item => item.ObjectType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.MetadataJson).HasColumnType("jsonb").IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.OfficeId, item.Action, item.OccurredAt });
        builder.HasIndex(item => new { item.OfficeId, item.ClientId, item.OccurredAt });
        }
}

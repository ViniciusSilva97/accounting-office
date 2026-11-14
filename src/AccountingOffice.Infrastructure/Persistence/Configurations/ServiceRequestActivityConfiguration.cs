using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ServiceRequestActivityConfiguration : IEntityTypeConfiguration<ServiceRequestActivity>
{
    public void Configure(EntityTypeBuilder<ServiceRequestActivity> builder)
    {
        builder.ToTable("service_request_activities");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ActorKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.PreviousStatus)
            .HasConversion<string>().HasMaxLength(20);
        builder.Property(item => item.CurrentStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Message).HasMaxLength(2000);
        builder.HasOne<ClientDocument>().WithMany()
            .HasForeignKey(item => item.RelatedDocumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany()
            .HasForeignKey(item => item.MentionedTeamMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.RequestId, item.OccurredAt });
        }
}

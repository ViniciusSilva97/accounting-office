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
        builder.ToTable("service_request_activities", table => table.HasCheckConstraint(
            "CK_service_request_activities_receipt_handoff",
            """
            ("Type" = 'ReceiptHandedOff' AND "RelatedDocumentId" IS NOT NULL AND "RelatedDocumentVersionId" IS NOT NULL)
                OR ("Type" <> 'ReceiptHandedOff' AND "RelatedDocumentVersionId" IS NULL)
            """));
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
        builder.HasOne<ClientDocumentVersion>().WithMany()
            .HasForeignKey(item => item.RelatedDocumentVersionId)
            .HasConstraintName("FK_service_request_activities_receipt_handoff_version")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.RequestId, item.RelatedDocumentVersionId })
            .HasDatabaseName("IX_service_request_activities_receipt_handoff")
            .IsUnique().HasFilter("""
                "RelatedDocumentVersionId" IS NOT NULL
                """);
        builder.HasOne<TeamMember>().WithMany()
            .HasForeignKey(item => item.MentionedTeamMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.RequestId, item.OccurredAt });
        }
}

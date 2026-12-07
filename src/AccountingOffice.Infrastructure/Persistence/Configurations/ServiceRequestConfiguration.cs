using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> builder)
    {
        builder.ToTable("service_requests", table =>
        {
            table.HasCheckConstraint(
                "CK_service_requests_kind",
                """
                "Kind" IS NULL OR ("Kind" = 'PayrollAdmission' AND "Type" = 'Payroll')
                """);
            table.HasCheckConstraint(
                "CK_service_requests_opening_actor",
                """
                ("CreatedByContactId" IS NOT NULL AND "CreatedByOfficeMemberId" IS NULL AND "IntakeChannel" IS NULL)
                OR ("CreatedByContactId" IS NULL AND "CreatedByOfficeMemberId" IS NOT NULL
                    AND "IntakeChannel" IS NOT NULL AND "IntakeChannel" IN ('Phone', 'InPerson', 'Message', 'Email'))
                """);
            table.HasCheckConstraint(
                "CK_service_requests_admission_intake",
                """
                ("AdmissionWorkerName" IS NULL AND "AdmissionJobTitle" IS NULL AND "AdmissionExpectedStartDate" IS NULL)
                OR ("Kind" IS NOT NULL AND "Kind" = 'PayrollAdmission'
                    AND "AdmissionWorkerName" IS NOT NULL AND length(btrim("AdmissionWorkerName")) > 0
                    AND "AdmissionJobTitle" IS NOT NULL AND length(btrim("AdmissionJobTitle")) > 0
                    AND "AdmissionExpectedStartDate" IS NOT NULL)
                """);
            table.HasCheckConstraint(
                "CK_service_requests_admission_review",
                """
                "AdmissionReviewedItems" = 0 OR
                ("Kind" IS NOT NULL AND "Kind" = 'PayrollAdmission' AND "AdmissionReviewedItems" BETWEEN 1 AND 15)
                """);
        });
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(item => item.IntakeChannel).HasConversion<string>().HasMaxLength(20);
        builder.Property(item => item.AdmissionWorkerName).HasMaxLength(180);
        builder.Property(item => item.AdmissionJobTitle).HasMaxLength(150);
        builder.Property(item => item.AdmissionReviewedItems).HasDefaultValue(AdmissionChecklistItem.None);
        builder.Property(item => item.Priority).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.ApprovalStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired().IsConcurrencyToken();
        builder.Property(item => item.ApprovalRequestedAt).IsConcurrencyToken();
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(4000).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientContact>().WithMany().HasForeignKey(item => item.CreatedByContactId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.CreatedByOfficeMemberId)
            .HasConstraintName("FK_service_requests_opened_by_member").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssignedTo)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Activities).WithOne()
            .HasForeignKey(item => item.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Activities)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(item => item.DocumentLinks).WithOne()
            .HasForeignKey(item => item.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.DocumentLinks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.OfficeId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => new { item.ClientId, item.Status, item.UpdatedAt });
        }
}

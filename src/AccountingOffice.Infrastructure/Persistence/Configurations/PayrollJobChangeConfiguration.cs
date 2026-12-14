using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollJobChangeConfiguration : IEntityTypeConfiguration<PayrollJobChange>
{
    public void Configure(EntityTypeBuilder<PayrollJobChange> builder)
    {
        builder.ToTable("payroll_job_changes", table =>
        {
            table.HasCheckConstraint("CK_payroll_job_changes_revision", """
                "Revision" > 0 AND (
                    ("CancelledAt" IS NULL AND "CancelledById" IS NULL AND "CancellationReason" IS NULL)
                    OR ("CancelledAt" IS NOT NULL AND "CancelledById" IS NOT NULL
                        AND "CancellationReason" IS NOT NULL AND length(btrim("CancellationReason")) > 0))
                """);
            table.HasCheckConstraint("CK_payroll_job_changes_confirmation", """
                ("ConfirmedAt" IS NULL AND "ConfirmedById" IS NULL AND "ConfirmationReference" IS NULL)
                OR ("ConfirmedAt" IS NOT NULL AND "ConfirmedById" IS NOT NULL
                    AND "CancelledAt" IS NULL
                    AND ("ConfirmationReference" IS NULL OR length(btrim("ConfirmationReference")) > 0))
                """);
        });
        builder.HasKey(change => new { change.ClientId, change.EmploymentRequestId, change.EffectiveDate, change.Revision });
        builder.HasIndex(change => new { change.ClientId, change.EmploymentRequestId, change.EffectiveDate })
            .IsUnique().HasFilter("\"CancelledAt\" IS NULL").HasDatabaseName("IX_payroll_job_changes_active_date");
        builder.Property(change => change.JobTitle).HasMaxLength(150).IsRequired();
        builder.Property(change => change.CancellationReason).HasMaxLength(300);
        builder.Property(change => change.ConfirmationReference).HasMaxLength(120);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(change => change.ConfirmedById)
            .HasConstraintName("FK_payroll_job_changes_confirmed_by").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PayrollEmployment>().WithMany()
            .HasForeignKey(change => new { change.ClientId, change.EmploymentRequestId })
            .HasPrincipalKey(employment => new { employment.ClientId, employment.RequestId })
            .HasConstraintName("FK_payroll_job_changes_employment").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(change => change.RecordedById)
            .HasConstraintName("FK_payroll_job_changes_actor").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(change => change.CancelledById)
            .HasConstraintName("FK_payroll_job_changes_cancelled_by").OnDelete(DeleteBehavior.Restrict);
    }
}

using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollJobChangeConfiguration : IEntityTypeConfiguration<PayrollJobChange>
{
    public void Configure(EntityTypeBuilder<PayrollJobChange> builder)
    {
        builder.ToTable("payroll_job_changes");
        builder.HasKey(change => new { change.ClientId, change.EmploymentRequestId, change.EffectiveDate });
        builder.Property(change => change.JobTitle).HasMaxLength(150).IsRequired();
        builder.HasOne<PayrollEmployment>().WithMany()
            .HasForeignKey(change => new { change.ClientId, change.EmploymentRequestId })
            .HasPrincipalKey(employment => new { employment.ClientId, employment.RequestId })
            .HasConstraintName("FK_payroll_job_changes_employment").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(change => change.RecordedById)
            .HasConstraintName("FK_payroll_job_changes_actor").OnDelete(DeleteBehavior.Restrict);
    }
}

using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollVacationConfiguration : IEntityTypeConfiguration<PayrollVacation>
{
    public void Configure(EntityTypeBuilder<PayrollVacation> builder)
    {
        builder.ToTable("payroll_vacations", table =>
        {
            table.HasCheckConstraint("CK_payroll_vacations_dates", """
                "EndDate" >= "StartDate"
                """);
            table.HasCheckConstraint("CK_payroll_vacations_cancellation", """
                ("CancelledAt" IS NULL AND "CancelledById" IS NULL AND "CancellationReason" IS NULL)
                OR ("CancelledAt" IS NOT NULL AND "CancelledById" IS NOT NULL
                    AND "CancellationReason" IS NOT NULL AND length(btrim("CancellationReason")) > 0)
                """);
            table.HasCheckConstraint("CK_payroll_vacations_confirmation", """
                ("ConfirmedAt" IS NULL AND "ConfirmedById" IS NULL AND "ConfirmationReference" IS NULL)
                OR ("ConfirmedAt" IS NOT NULL AND "ConfirmedById" IS NOT NULL
                    AND "CancelledAt" IS NULL
                    AND ("ConfirmationReference" IS NULL OR length(btrim("ConfirmationReference")) > 0))
                """);
        });
        builder.HasKey(vacation => vacation.Id);
        builder.HasIndex(vacation => new { vacation.ClientId, vacation.EmploymentRequestId, vacation.StartDate })
            .HasDatabaseName("IX_payroll_vacations_employment_date");
        builder.Property(vacation => vacation.CancellationReason).HasMaxLength(300);
        builder.Property(vacation => vacation.ConfirmationReference).HasMaxLength(120);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(vacation => vacation.ConfirmedById)
            .HasConstraintName("FK_payroll_vacations_confirmed_by").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PayrollEmployment>().WithMany()
            .HasForeignKey(vacation => new { vacation.ClientId, vacation.EmploymentRequestId })
            .HasPrincipalKey(employment => new { employment.ClientId, employment.RequestId })
            .HasConstraintName("FK_payroll_vacations_employment").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(vacation => vacation.RecordedById)
            .HasConstraintName("FK_payroll_vacations_actor").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(vacation => vacation.CancelledById)
            .HasConstraintName("FK_payroll_vacations_cancelled_by").OnDelete(DeleteBehavior.Restrict);
    }
}

using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollAbsenceConfiguration : IEntityTypeConfiguration<PayrollAbsence>
{
    public void Configure(EntityTypeBuilder<PayrollAbsence> builder)
    {
        builder.ToTable("payroll_absences", table => table.HasCheckConstraint("CK_payroll_absences_closure", """
            ("LastDay" IS NULL AND "ClosedAt" IS NULL AND "ClosedById" IS NULL)
            OR ("LastDay" IS NOT NULL AND "LastDay" >= "StartDate" AND "ClosedAt" IS NOT NULL AND "ClosedById" IS NOT NULL)
            """));
        builder.HasKey(absence => absence.Id);
        builder.HasIndex(absence => new { absence.ClientId, absence.EmploymentRequestId, absence.StartDate })
            .IsUnique().HasDatabaseName("IX_payroll_absences_start");
        builder.HasIndex(absence => new { absence.ClientId, absence.EmploymentRequestId })
            .IsUnique().HasFilter("\"LastDay\" IS NULL").HasDatabaseName("IX_payroll_absences_open");
        builder.HasOne<PayrollEmployment>().WithMany()
            .HasForeignKey(absence => new { absence.ClientId, absence.EmploymentRequestId })
            .HasPrincipalKey(employment => new { employment.ClientId, employment.RequestId })
            .HasConstraintName("FK_payroll_absences_employment").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(absence => absence.RecordedById)
            .HasConstraintName("FK_payroll_absences_actor").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(absence => absence.ClosedById)
            .HasConstraintName("FK_payroll_absences_closed_by").OnDelete(DeleteBehavior.Restrict);
    }
}

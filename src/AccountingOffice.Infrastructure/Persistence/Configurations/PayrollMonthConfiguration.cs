using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Payroll;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollMonthConfiguration : IEntityTypeConfiguration<PayrollMonth>
{
    public void Configure(EntityTypeBuilder<PayrollMonth> builder)
    {
        builder.ToTable("payroll_months", table =>
        {
            table.HasCheckConstraint("CK_payroll_months_period", """extract(day from "Period") = 1""");
            table.HasCheckConstraint(
                "CK_payroll_months_processing",
                """
                ("ProcessedAt" IS NULL AND "ProcessedById" IS NULL AND "ExternalReference" IS NULL)
                OR ("ProcessedAt" IS NOT NULL AND "ProcessedById" IS NOT NULL)
                """);
            table.HasCheckConstraint(
                "CK_payroll_months_closure",
                """
                ("ClosedAt" IS NULL AND "ClosedById" IS NULL)
                OR ("ClosedAt" IS NOT NULL AND "ClosedById" IS NOT NULL AND "ProcessedAt" IS NOT NULL)
                """);
        });
        builder.HasKey(month => new { month.ClientId, month.Period });
        builder.Property(month => month.ExternalReference).HasMaxLength(120);
        builder.HasOne<Client>().WithMany().HasForeignKey(month => month.ClientId)
            .HasConstraintName("FK_payroll_months_client").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(month => month.OpenedById)
            .HasConstraintName("FK_payroll_months_opened_by").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(month => month.ProcessedById)
            .HasConstraintName("FK_payroll_months_processed_by").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(month => month.ClosedById)
            .HasConstraintName("FK_payroll_months_closed_by").OnDelete(DeleteBehavior.Restrict);
    }
}

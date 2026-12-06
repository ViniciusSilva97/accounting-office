using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Payroll;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollMonthItemConfiguration : IEntityTypeConfiguration<PayrollMonthItem>
{
    public void Configure(EntityTypeBuilder<PayrollMonthItem> builder)
    {
        builder.ToTable("payroll_month_items", table => table.HasCheckConstraint(
            "CK_payroll_month_items_resolution",
            """
            ("ResolvedAt" IS NULL AND "ResolvedById" IS NULL) OR ("ResolvedAt" IS NOT NULL AND "ResolvedById" IS NOT NULL)
            """));
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.HasIndex(item => new { item.ClientId, item.Period, item.Title }).IsUnique();
        builder.HasOne<PayrollMonth>().WithMany().HasForeignKey(item => new { item.ClientId, item.Period })
            .HasConstraintName("FK_payroll_month_items_month").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.OpenedById)
            .HasConstraintName("FK_payroll_month_items_opened_by").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.ResolvedById)
            .HasConstraintName("FK_payroll_month_items_resolved_by").OnDelete(DeleteBehavior.Restrict);
    }
}

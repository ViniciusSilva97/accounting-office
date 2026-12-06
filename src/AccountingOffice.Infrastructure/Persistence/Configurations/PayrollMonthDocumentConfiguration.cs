using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Payroll;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class PayrollMonthDocumentConfiguration : IEntityTypeConfiguration<PayrollMonthDocument>
{
    public void Configure(EntityTypeBuilder<PayrollMonthDocument> builder)
    {
        builder.ToTable("payroll_month_documents", table =>
        {
            table.HasCheckConstraint("CK_payroll_month_documents_kind", "\"Kind\" IN ('Receipt', 'Guide')");
            table.HasCheckConstraint("CK_payroll_month_documents_removal", """
                ("RemovedAt" IS NULL AND "RemovedById" IS NULL) OR ("RemovedAt" IS NOT NULL AND "RemovedById" IS NOT NULL)
                """);
        });
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Id).ValueGeneratedNever();
        builder.Property(link => link.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(link => new { link.ClientId, link.Period, link.VersionId }).IsUnique()
            .HasFilter("\"RemovedAt\" IS NULL").HasDatabaseName("IX_payroll_month_documents_active");
        builder.HasOne<PayrollMonth>().WithMany().HasForeignKey(link => new { link.ClientId, link.Period })
            .HasConstraintName("FK_payroll_month_documents_month").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientDocumentVersion>().WithMany().HasForeignKey(link => link.VersionId)
            .HasConstraintName("FK_payroll_month_documents_version").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(link => link.LinkedById)
            .HasConstraintName("FK_payroll_month_documents_linked_by").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(link => link.RemovedById)
            .HasConstraintName("FK_payroll_month_documents_removed_by").OnDelete(DeleteBehavior.Restrict);
    }
}

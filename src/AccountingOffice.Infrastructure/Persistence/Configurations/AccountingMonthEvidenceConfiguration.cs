using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AccountingMonthEvidenceConfiguration : IEntityTypeConfiguration<AccountingMonthEvidence>
{
    public void Configure(EntityTypeBuilder<AccountingMonthEvidence> builder)
    {
        builder.ToTable("accounting_month_evidence", table => table.HasCheckConstraint("CK_accounting_month_evidence_removal", """
            ("RemovedAt" IS NULL) = ("RemovedById" IS NULL)
            """));
        builder.HasKey(row => new { row.ClientId, row.Period, row.Id });
        builder.Property(row => row.DocumentTitle).HasMaxLength(180).IsRequired();
        builder.HasIndex(row => new { row.ClientId, row.Period, row.VersionId })
            .HasDatabaseName("IX_accounting_month_evidence_active").IsUnique().HasFilter("\"RemovedAt\" IS NULL");
        builder.HasOne<AccountingMonth>().WithMany().HasForeignKey(row => new { row.ClientId, row.Period })
            .HasConstraintName("FK_accounting_evidence_month").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientDocumentVersion>().WithMany().HasForeignKey(row => row.VersionId)
            .HasConstraintName("FK_accounting_evidence_version").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.LinkedById)
            .HasConstraintName("FK_accounting_evidence_linked_by").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.RemovedById)
            .HasConstraintName("FK_accounting_evidence_removed_by").OnDelete(DeleteBehavior.Restrict);
    }
}

using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("journal_entries", table =>
        {
            table.HasCheckConstraint("CK_journal_entries_amount", "\"Amount\" > 0 AND \"Amount\" <= 999999999999.99");
            table.HasCheckConstraint("CK_journal_entries_distinct_accounts", "\"DebitCode\" <> \"CreditCode\"");
            table.HasCheckConstraint("CK_journal_entries_reversal", "\"ReversesId\" <> \"Id\"");
            table.HasCheckConstraint("CK_journal_entries_period",
                "\"EntryDate\" >= \"Period\" AND \"EntryDate\" < \"Period\" + INTERVAL '1 month'");
        });
        builder.HasKey(entry => new { entry.ClientId, entry.Period, entry.Id });
        builder.Property(entry => entry.Description).HasMaxLength(240);
        builder.Property(entry => entry.DebitCode).HasMaxLength(24);
        builder.Property(entry => entry.CreditCode).HasMaxLength(24);
        builder.Property(entry => entry.Amount).HasPrecision(14, 2);
        builder.HasOne<AccountingMonth>().WithMany()
            .HasForeignKey(entry => new { entry.ClientId, entry.Period }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LedgerAccount>().WithMany()
            .HasForeignKey(entry => new { entry.ClientId, entry.DebitCode }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<LedgerAccount>().WithMany()
            .HasForeignKey(entry => new { entry.ClientId, entry.CreditCode }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AccountingMonthEvidence>().WithMany()
            .HasForeignKey(entry => new { entry.ClientId, entry.Period, entry.EvidenceId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(entry => entry.CreatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(entry => new { entry.ClientId, entry.Period, entry.ReversesId })
            .HasConstraintName("FK_journal_entries_original").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entry => new { entry.ClientId, entry.Period, entry.ReversesId })
            .HasDatabaseName("IX_journal_entries_reversal").IsUnique().HasFilter("\"ReversesId\" IS NOT NULL");
        builder.HasIndex(entry => new { entry.ClientId, entry.Period, entry.EntryDate, entry.Id });
    }
}

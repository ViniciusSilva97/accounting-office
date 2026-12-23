using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class LedgerAccountConfiguration : IEntityTypeConfiguration<LedgerAccount>
{
    public void Configure(EntityTypeBuilder<LedgerAccount> builder)
    {
        builder.ToTable("ledger_accounts", table =>
        {
            table.HasCheckConstraint("CK_ledger_accounts_group", "\"Group\" BETWEEN 1 AND 5");
            table.HasCheckConstraint("CK_ledger_accounts_code", "\"Code\" ~ '^[0-9]+([.][0-9]+)*$'");
        });
        builder.HasKey(account => new { account.ClientId, account.Code });
        builder.Property(account => account.Code).HasMaxLength(24);
        builder.Property(account => account.Name).HasMaxLength(120).IsRequired();
        builder.Property(account => account.Group).HasConversion<int>();
        builder.HasOne<Client>().WithMany().HasForeignKey(account => account.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(account => account.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}

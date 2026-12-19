using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AccountingMonthConfiguration : IEntityTypeConfiguration<AccountingMonth>
{
    public void Configure(EntityTypeBuilder<AccountingMonth> builder)
    {
        builder.ToTable("accounting_months", table =>
        {
            table.HasCheckConstraint("CK_accounting_months_period", "EXTRACT(DAY FROM \"Period\") = 1");
            table.HasCheckConstraint("CK_accounting_months_checklist", "\"Checklist\" BETWEEN 0 AND 7");
            table.HasCheckConstraint("CK_accounting_months_review", """
                ("ReviewedAt" IS NULL AND "ReviewedById" IS NULL)
                OR ("ReviewedAt" IS NOT NULL AND "ReviewedById" IS NOT NULL AND "Checklist" = 7)
                """);
        });
        builder.HasKey(month => new { month.ClientId, month.Period });
        builder.Property(month => month.Checklist).HasConversion<int>().HasDefaultValue(AccountingChecklist.None);
        builder.HasOne<Client>().WithMany().HasForeignKey(month => month.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(month => month.OpenedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(month => month.ReviewedById).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AccountingMonthItemConfiguration : IEntityTypeConfiguration<AccountingMonthItem>
{
    public void Configure(EntityTypeBuilder<AccountingMonthItem> builder)
    {
        builder.ToTable("accounting_month_items", table => table.HasCheckConstraint("CK_accounting_month_items_resolution", """
            ("ResolvedAt" IS NULL) = ("ResolvedById" IS NULL)
            """));
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.HasOne<AccountingMonth>().WithMany().HasForeignKey(item => new { item.ClientId, item.Period })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.OpenedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.ResolvedById).OnDelete(DeleteBehavior.Restrict);
    }
}

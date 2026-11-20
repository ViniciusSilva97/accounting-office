using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalRecurrenceConfiguration : IEntityTypeConfiguration<FiscalRecurrence>
{
    public void Configure(EntityTypeBuilder<FiscalRecurrence> builder)
    {
        builder.ToTable("fiscal_recurrences");
        builder.HasKey(row => row.Id);
        builder.HasAlternateKey(row => new { row.Id, row.OfficeId, row.ClientId });
        builder.HasIndex(row => new { row.OfficeId, row.ClientId }).IsUnique();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.Property(row => row.Mode).HasMaxLength(12).HasDefaultValue("Assisted").IsRequired().Metadata
            .SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Throw);
        builder.Property(row => row.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(row => row.Failure).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(row => row.OfficeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(row => row.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.UpdatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FiscalTemplateRevision>().WithMany()
            .HasForeignKey(row => new { row.OfficeId, row.TemplateRevisionId })
            .HasPrincipalKey(row => new { row.OfficeId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

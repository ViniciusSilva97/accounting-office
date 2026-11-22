using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalObligationConfiguration : IEntityTypeConfiguration<FiscalObligation>
{
    public void Configure(EntityTypeBuilder<FiscalObligation> b)
    {
        b.ToTable("fiscal_obligations"); b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(160).IsRequired(); b.Property(x => x.Reference).HasMaxLength(500).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Version).IsConcurrencyToken();
        foreach (var name in new[] { nameof(FiscalObligation.Period), nameof(FiscalObligation.CreatedAt), nameof(FiscalObligation.CreatedById) })
            b.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        b.HasIndex(x => new { x.OfficeId, x.DueDate, x.Id });
        b.HasIndex(x => new { x.ClientId, x.Period });
        b.HasOne<Client>().WithMany().HasForeignKey(x => new { x.ClientId, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.AssigneeId, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.CreatedById, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.UpdatedById, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
    }
}

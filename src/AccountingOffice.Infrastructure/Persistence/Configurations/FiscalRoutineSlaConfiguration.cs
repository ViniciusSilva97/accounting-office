using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalRoutineSlaConfiguration : IEntityTypeConfiguration<FiscalRoutineSla>
{
    public void Configure(EntityTypeBuilder<FiscalRoutineSla> b)
    {
        b.ToTable("fiscal_routine_slas"); b.HasKey(x => x.Id);
        foreach (var name in new[] { "OfficeId", "ClientId", "CreatedById", "CreatedAt" })
            b.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        b.Property(x => x.TimezoneId).HasMaxLength(100).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        b.HasOne<FiscalRoutine>().WithMany().HasForeignKey(x => new { x.Id, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.CreatedById, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.UpdatedById, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.ReleasedById, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
    }
}

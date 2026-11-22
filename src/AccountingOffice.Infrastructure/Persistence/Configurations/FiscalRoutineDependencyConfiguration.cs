using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalRoutineDependencyConfiguration : IEntityTypeConfiguration<FiscalRoutineDependency>
{
    public void Configure(EntityTypeBuilder<FiscalRoutineDependency> b)
    {
        b.ToTable("fiscal_routine_dependencies"); b.HasKey(x => x.Id);
        foreach (var name in new[] { "OfficeId", "ClientId", "RoutineId", "Period", "PrerequisiteId", "PrerequisitePeriod", "CreatedById", "CreatedAt", "Reason" })
            b.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        b.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        b.Property(x => x.CancellationReason).HasMaxLength(1000);
        b.HasOne<FiscalRoutine>().WithMany().HasForeignKey(x => new { x.RoutineId, x.OfficeId, x.ClientId, x.Period })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId, x.ClientId, x.Period }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalRoutine>().WithMany().HasForeignKey(x => new { x.PrerequisiteId, x.OfficeId, x.ClientId, x.PrerequisitePeriod })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId, x.ClientId, x.Period }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.CreatedById, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeamMember>().WithMany().HasForeignKey(x => new { x.CancelledById, x.OfficeId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.RoutineId, x.PrerequisiteId }).IsUnique().HasFilter("\"CancelledAt\" IS NULL");
    }
}

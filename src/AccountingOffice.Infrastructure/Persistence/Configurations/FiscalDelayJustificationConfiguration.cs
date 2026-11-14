using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalDelayJustificationConfiguration : IEntityTypeConfiguration<FiscalDelayJustification>
{
    public void Configure(EntityTypeBuilder<FiscalDelayJustification> justification)
    {
        justification.ToTable("fiscal_delay_justifications");
        justification.HasKey(item => item.Id);
        justification.Property(item => item.Reason).HasMaxLength(FiscalDelayJustification.MaxReasonLength).IsRequired();
        justification.HasIndex(item => new { item.RoutineId, item.RecordedAt, item.Id });
        justification.HasOne<FiscalRoutine>().WithMany().HasForeignKey(item => item.RoutineId).OnDelete(DeleteBehavior.Restrict);
        justification.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
    }
}

using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalRecurrenceRunConfiguration : IEntityTypeConfiguration<FiscalRecurrenceRun>
{
    public void Configure(EntityTypeBuilder<FiscalRecurrenceRun> builder)
    {
        builder.ToTable("fiscal_recurrence_runs");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.RecurrenceId, row.ControlVersion }).IsUnique();
        builder.Property(row => row.Outcome).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(row => row.Failure).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.HasOne<FiscalRecurrence>().WithMany()
            .HasForeignKey(row => new { row.RecurrenceId, row.OfficeId, row.ClientId })
            .HasPrincipalKey(row => new { row.Id, row.OfficeId, row.ClientId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FiscalRoutine>().WithMany()
            .HasForeignKey(row => new { row.RoutineId, row.OfficeId, row.ClientId })
            .HasPrincipalKey(row => new { row.Id, row.OfficeId, row.ClientId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.ExecutedById).OnDelete(DeleteBehavior.Restrict);
    }
}

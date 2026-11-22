using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalAutomationApprovalConfiguration : IEntityTypeConfiguration<FiscalAutomationApproval>
{
    public void Configure(EntityTypeBuilder<FiscalAutomationApproval> builder)
    {
        builder.ToTable("fiscal_automation_approvals");
        builder.HasKey(row => row.Id);
        builder.HasAlternateKey(row => new { row.Id, row.RecurrenceId, row.OfficeId, row.ClientId });
        builder.HasIndex(row => new { row.RecurrenceId, row.Sequence }).IsUnique();
        builder.Property(row => row.Decision).HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(row => row.Policy).HasMaxLength(40).IsRequired();
        builder.Property(row => row.Timezone).HasMaxLength(100).IsRequired();
        builder.Property(row => row.Reason).HasMaxLength(500).IsRequired();
        builder.HasOne<FiscalRecurrence>().WithMany().HasForeignKey(row => new { row.RecurrenceId, row.OfficeId, row.ClientId })
            .HasPrincipalKey(row => new { row.Id, row.OfficeId, row.ClientId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FiscalAutomationApproval>().WithMany().HasForeignKey(row => new { row.PreviousId, row.RecurrenceId, row.OfficeId, row.ClientId })
            .HasPrincipalKey(row => new { row.Id, row.RecurrenceId, row.OfficeId, row.ClientId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => new { row.ActorId, row.OfficeId })
            .HasPrincipalKey(row => new { row.Id, row.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(row => new { row.ResponsibleId, row.OfficeId })
            .HasPrincipalKey(row => new { row.Id, row.OfficeId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FiscalTemplateRevision>().WithMany().HasForeignKey(row => new { row.OfficeId, row.TemplateRevisionId })
            .HasPrincipalKey(row => new { row.OfficeId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FiscalChecklistRevision>().WithMany().HasForeignKey(row => new { row.OfficeId, row.ChecklistRevisionId })
            .HasPrincipalKey(row => new { row.OfficeId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

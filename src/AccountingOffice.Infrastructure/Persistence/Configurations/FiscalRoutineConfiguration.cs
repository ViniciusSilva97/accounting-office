using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalRoutineConfiguration : IEntityTypeConfiguration<FiscalRoutine>
{
    public void Configure(EntityTypeBuilder<FiscalRoutine> routine)
    {
        routine.ToTable("fiscal_routines", table => table.HasCheckConstraint("CK_fiscal_routines_external_processing", """
            ("ExternalProcessedAt" IS NULL AND "ExternalProcessedById" IS NULL AND "ExternalProcessingReference" IS NULL)
            OR ("ExternalProcessedAt" IS NOT NULL AND "ExternalProcessedById" IS NOT NULL
                AND "CompletedSteps" = "TotalSteps"
                AND ("ExternalProcessingReference" IS NULL OR length(btrim("ExternalProcessingReference")) > 0))
            """));
        routine.HasKey(item => item.Id);
        routine.HasAlternateKey(item => new { item.Id, item.OfficeId, item.ClientId });
        routine.Property(item => item.ChecklistRevisionId).Metadata
            .SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Throw);
        routine.HasOne<FiscalChecklistRevision>().WithMany().HasForeignKey(item => item.ChecklistRevisionId)
            .OnDelete(DeleteBehavior.Restrict);
        routine.Property(item => item.TemplateRevisionId).Metadata
            .SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Throw);
        routine.HasOne<FiscalTemplateRevision>().WithMany()
            .HasForeignKey(item => new { item.OfficeId, item.TemplateRevisionId })
            .HasPrincipalKey(item => new { item.OfficeId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        foreach (var name in new[] { nameof(FiscalRoutine.ReviewTitle), nameof(FiscalRoutine.PendingTitle), nameof(FiscalRoutine.ReleaseTitle) })
            routine.Property<string>(name).Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Throw);
        routine.Property(item => item.WorkflowVersion).HasDefaultValue(1);
        routine.Property(item => item.TotalSteps).HasDefaultValue(3);
        routine.Property<int[]>("_stepOrder").HasField("_stepOrder")
            .HasColumnName("StepOrder").HasDefaultValueSql("ARRAY[0, 1, 2]");
        routine.Ignore(item => item.Steps);
        routine.Property(item => item.ReviewTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        routine.Property(item => item.PendingTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        routine.Property(item => item.ReleaseTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        routine.HasIndex(item => new { item.OfficeId, item.ClientId, item.Period }).IsUnique();
        routine.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId).OnDelete(DeleteBehavior.Restrict);
        routine.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId).OnDelete(DeleteBehavior.Restrict);
        routine.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssigneeId).OnDelete(DeleteBehavior.Restrict);
        routine.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        routine.Property(item => item.ExternalProcessingReference).HasMaxLength(120);
        routine.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.ExternalProcessedById)
            .HasConstraintName("FK_fiscal_routines_external_processed_by").OnDelete(DeleteBehavior.Restrict);
    }
}



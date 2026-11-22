using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class FiscalAutomationAuthorizationConfiguration : IEntityTypeConfiguration<FiscalAutomationAuthorization>
{
    public void Configure(EntityTypeBuilder<FiscalAutomationAuthorization> b)
    {
        b.ToTable("fiscal_automation_authorizations"); b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.Id, x.RecurrenceId, x.OfficeId, x.ClientId });
        b.Property(x => x.Policy).HasMaxLength(40).IsRequired(); b.Property(x => x.Timezone).HasMaxLength(100).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.HasOne<FiscalRecurrence>().WithMany().HasForeignKey(x => new { x.RecurrenceId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalAutomationApproval>().WithMany().HasForeignKey(x => new { x.PreparationId, x.RecurrenceId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.RecurrenceId, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountingOffice.Domain.Identity.TeamMember>().WithMany().HasForeignKey("AuthorizedById", "OfficeId")
            .HasPrincipalKey("Id", "OfficeId").OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountingOffice.Domain.Identity.TeamMember>().WithMany().HasForeignKey("ResponsibleId", "OfficeId")
            .HasPrincipalKey("Id", "OfficeId").OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalTemplateRevision>().WithMany().HasForeignKey("OfficeId", "TemplateRevisionId")
            .HasPrincipalKey("OfficeId", "Id").OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalChecklistRevision>().WithMany().HasForeignKey("OfficeId", "ChecklistRevisionId")
            .HasPrincipalKey("OfficeId", "Id").OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class FiscalAutomationPolicyConfiguration : IEntityTypeConfiguration<FiscalAutomationPolicy>
{
    public void Configure(EntityTypeBuilder<FiscalAutomationPolicy> b)
    {
        b.ToTable("fiscal_automation_policies"); b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.Id, x.RecurrenceId, x.OfficeId, x.ClientId });
        b.HasIndex(x => x.RecurrenceId).IsUnique(); b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Failure).HasConversion<string>().HasMaxLength(40).IsRequired();
        b.HasOne<FiscalRecurrence>().WithMany().HasForeignKey(x => new { x.RecurrenceId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalAutomationAuthorization>().WithMany().HasForeignKey(x => new { x.AuthorizationId, x.RecurrenceId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.RecurrenceId, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class FiscalAutomationAttemptConfiguration : IEntityTypeConfiguration<FiscalAutomationAttempt>
{
    public void Configure(EntityTypeBuilder<FiscalAutomationAttempt> b)
    {
        b.ToTable("fiscal_automation_attempts"); b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.Id, x.PolicyId, x.AuthorizationId, x.RecurrenceId, x.OfficeId, x.ClientId });
        b.HasOne<FiscalAutomationPolicy>().WithMany().HasForeignKey(x => new { x.PolicyId, x.RecurrenceId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.RecurrenceId, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalAutomationAuthorization>().WithMany().HasForeignKey(x => new { x.AuthorizationId, x.RecurrenceId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.RecurrenceId, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
    }
}
internal sealed class FiscalAutomationRunConfiguration : IEntityTypeConfiguration<FiscalAutomationRun>
{
    public void Configure(EntityTypeBuilder<FiscalAutomationRun> b)
    {
        b.ToTable("fiscal_automation_runs"); b.HasKey(x => x.Id); b.HasIndex(x => x.AttemptId).IsUnique();
        b.HasIndex(x => new { x.PolicyId, x.RecordedAt });
        b.Property(x => x.Executor).HasMaxLength(40).IsRequired();
        b.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Failure).HasConversion<string>().HasMaxLength(40).IsRequired();
        b.HasOne<FiscalAutomationAttempt>().WithMany().HasForeignKey(x => new { x.AttemptId, x.PolicyId, x.AuthorizationId, x.RecurrenceId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.PolicyId, x.AuthorizationId, x.RecurrenceId, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FiscalRoutine>().WithMany().HasForeignKey(x => new { x.RoutineId, x.OfficeId, x.ClientId })
            .HasPrincipalKey(x => new { x.Id, x.OfficeId, x.ClientId }).OnDelete(DeleteBehavior.Restrict);
    }
}

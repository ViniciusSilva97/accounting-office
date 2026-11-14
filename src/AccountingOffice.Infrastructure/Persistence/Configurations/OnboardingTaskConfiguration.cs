using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class OnboardingTaskConfiguration : IEntityTypeConfiguration<OnboardingTask>
{
    public void Configure(EntityTypeBuilder<OnboardingTask> builder)
    {
        builder.ToTable("onboarding_tasks");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Code).HasMaxLength(60).IsRequired();
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Description).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssignedTo)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.ClientId, item.Code }).IsUnique();
        }
}

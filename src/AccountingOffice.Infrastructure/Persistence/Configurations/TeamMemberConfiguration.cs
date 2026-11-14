using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> builder)
    {
        builder.ToTable("team_members");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.FullName).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => item.Email).IsUnique();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        }
}

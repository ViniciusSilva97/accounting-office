using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> user)
    {
        user.ToTable("identity_users");
        user.Property(item => item.FullName).HasMaxLength(180).IsRequired();
        user.Property(item => item.Role).HasConversion<string>().HasMaxLength(20);
        user.Property(item => item.UserKind).HasConversion<string>().HasMaxLength(20).IsRequired();
        user.HasIndex(item => item.TeamMemberId).IsUnique()
            .HasFilter("\"TeamMemberId\" IS NOT NULL");
        user.HasIndex(item => item.ClientContactId).IsUnique()
            .HasFilter("\"ClientContactId\" IS NOT NULL");
        user.HasIndex(item => item.PortalInvitationId).IsUnique()
            .HasFilter("\"PortalInvitationId\" IS NOT NULL");
        user.HasIndex(item => item.ClientId);
        user.HasOne<TeamMember>().WithOne().HasForeignKey<ApplicationUser>(item => item.TeamMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        user.HasOne<ClientContact>().WithOne()
            .HasForeignKey<ApplicationUser>(item => item.ClientContactId)
            .OnDelete(DeleteBehavior.Restrict);
        user.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        user.HasOne<ClientPortalInvitation>().WithOne()
            .HasForeignKey<ApplicationUser>(item => item.PortalInvitationId)
            .OnDelete(DeleteBehavior.Restrict);

        }
}

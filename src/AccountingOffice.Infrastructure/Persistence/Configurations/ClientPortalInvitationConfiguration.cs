using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ClientPortalInvitationConfiguration : IEntityTypeConfiguration<ClientPortalInvitation>
{
    public void Configure(EntityTypeBuilder<ClientPortalInvitation> builder)
    {
        builder.ToTable("client_portal_invitations");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(item => item.TokenHash).IsUnique();
        builder.HasIndex(item => new { item.ClientId, item.ContactId });
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientContact>().WithMany().HasForeignKey(item => item.ContactId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
        }
}

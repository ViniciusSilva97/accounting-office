using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ClientAssignmentConfiguration : IEntityTypeConfiguration<ClientAssignment>
{
    public void Configure(EntityTypeBuilder<ClientAssignment> builder)
    {
        builder.ToTable("client_assignments");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.AccessLevel).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssignedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.ClientId, item.UserId })
            .IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL");
        }
}

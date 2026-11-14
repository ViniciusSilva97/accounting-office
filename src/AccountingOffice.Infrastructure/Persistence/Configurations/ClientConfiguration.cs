using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ClientConfiguration : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> builder)
    {
        builder.ToTable("clients");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.EntityType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.TaxId).HasMaxLength(14).IsRequired();
        builder.Property(item => item.LegalName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.TradeName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ServiceScope).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.Phone).HasMaxLength(30).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => new { item.OfficeId, item.EntityType, item.TaxId }).IsUnique();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Assignments).WithOne().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.OnboardingTasks).WithOne().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Contacts).WithOne().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(item => item.PortalInvitations).WithOne()
            .HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(item => item.Assignments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.OnboardingTasks).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.Contacts).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.PortalInvitations)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        }
}

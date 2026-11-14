using AccountingOffice.Domain.Clients;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ClientContactConfiguration : IEntityTypeConfiguration<ClientContact>
{
    public void Configure(EntityTypeBuilder<ClientContact> builder)
    {
        builder.ToTable("client_contacts");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.FullName).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.Phone).HasMaxLength(30).IsRequired();
        builder.Property(item => item.Role).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.HasIndex(item => new { item.ClientId, item.Email }).IsUnique();
        }
}

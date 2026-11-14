using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ClientDocumentConfiguration : IEntityTypeConfiguration<ClientDocument>
{
    public void Configure(EntityTypeBuilder<ClientDocument> builder)
    {
        builder.ToTable("client_documents");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Category).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Versions).WithOne()
            .HasForeignKey(item => item.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(item => item.Activities).WithOne()
            .HasForeignKey(item => item.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Versions)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.Activities)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.OfficeId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => new { item.ClientId, item.Category, item.Competence });
        }
}

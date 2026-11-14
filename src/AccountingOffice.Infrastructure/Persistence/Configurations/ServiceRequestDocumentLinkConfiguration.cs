using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class ServiceRequestDocumentLinkConfiguration : IEntityTypeConfiguration<ServiceRequestDocumentLink>
{
    public void Configure(EntityTypeBuilder<ServiceRequestDocumentLink> builder)
    {
        builder.ToTable("service_request_document_links");
        builder.HasKey(item => item.Id);
        builder.Ignore(item => item.IsActive);
        builder.Property(item => item.Role)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.LinkedByKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.UnlinkedByKind)
            .HasConversion<string>().HasMaxLength(20);
        builder.HasOne<ClientDocument>().WithMany()
            .HasForeignKey(item => item.DocumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.RequestId, item.DocumentId })
            .IsUnique()
            .HasFilter("\"UnlinkedAt\" IS NULL");
        builder.HasIndex(item => new { item.DocumentId, item.LinkedAt });
        }
}

using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Domain.Support;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class SupportConversationConfiguration : IEntityTypeConfiguration<SupportConversation>
{
    public void Configure(EntityTypeBuilder<SupportConversation> builder)
    {
        builder.ToTable("support_conversations");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Subject).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Status)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientContact>().WithMany()
            .HasForeignKey(item => item.CreatedByContactId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceRequest>().WithMany()
            .HasForeignKey(item => item.RelatedServiceRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientDocument>().WithMany()
            .HasForeignKey(item => item.RelatedDocumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany()
            .HasForeignKey(item => item.AssignedToMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Entries).WithOne()
            .HasForeignKey(item => item.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Entries)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.OfficeId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => new { item.ClientId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => item.RelatedServiceRequestId);
        builder.HasIndex(item => item.RelatedDocumentId);
        }
}

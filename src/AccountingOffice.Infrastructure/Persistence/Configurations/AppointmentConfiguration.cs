using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> item)
    {
        item.ToTable("appointments");
        item.HasKey(row => row.Id);
        item.Property(row => row.Id).ValueGeneratedNever();
        item.Property(row => row.Status).HasConversion<string>().HasMaxLength(20);
        item.Property(row => row.CancelledByKind).HasConversion<string>().HasMaxLength(20);
        foreach (var name in new[] { nameof(Appointment.OfficeId), nameof(Appointment.ClientId),
            nameof(Appointment.RequestedById), nameof(Appointment.ConversationId), nameof(Appointment.StartsAt),
            nameof(Appointment.EndsAt), nameof(Appointment.RequestedAt) })
            item.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        item.HasIndex(row => new { row.OfficeId, row.ClientId, row.StartsAt });
        item.HasIndex(row => new { row.AssigneeId, row.Status, row.StartsAt });
        item.HasOne<Office>().WithMany().HasForeignKey(row => row.OfficeId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<Client>().WithMany().HasForeignKey(row => row.ClientId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<ClientContact>().WithMany().HasForeignKey(row => row.RequestedById).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<SupportConversation>().WithMany().HasForeignKey(row => row.ConversationId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.AssigneeId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.ConfirmedById).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.AdmittedById).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.FinishedById).OnDelete(DeleteBehavior.Restrict);
    }
}


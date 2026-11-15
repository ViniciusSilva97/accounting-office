using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentParticipantConfiguration : IEntityTypeConfiguration<AppointmentParticipant>
{
    public void Configure(EntityTypeBuilder<AppointmentParticipant> item)
    {
        item.ToTable("appointment_participants");
        item.HasKey(row => row.Id);
        item.Property(row => row.Id).ValueGeneratedNever();
        item.Property(row => row.Kind).HasConversion<string>().HasMaxLength(20);
        item.Ignore(row => row.GuestId);
        foreach (var name in new[] { nameof(AppointmentParticipant.AppointmentId), nameof(AppointmentParticipant.OfficeId),
            nameof(AppointmentParticipant.ClientId), nameof(AppointmentParticipant.Kind), nameof(AppointmentParticipant.ContactId),
            nameof(AppointmentParticipant.MemberId), nameof(AppointmentParticipant.InvitedById), nameof(AppointmentParticipant.InvitedAt) })
            item.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        item.HasIndex(row => new { row.AppointmentId, row.ContactId }).IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL AND \"ContactId\" IS NOT NULL");
        item.HasIndex(row => new { row.AppointmentId, row.MemberId }).IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL AND \"MemberId\" IS NOT NULL");
        item.HasOne<Appointment>().WithMany().HasForeignKey(row => row.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<ClientContact>().WithMany().HasForeignKey(row => row.ContactId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.MemberId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.InvitedById).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.AdmittedById).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.RevokedById).OnDelete(DeleteBehavior.Restrict);
    }
}

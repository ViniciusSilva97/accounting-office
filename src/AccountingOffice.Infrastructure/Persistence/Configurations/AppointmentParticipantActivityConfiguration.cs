using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentParticipantActivityConfiguration : IEntityTypeConfiguration<AppointmentParticipantActivity>
{
    public void Configure(EntityTypeBuilder<AppointmentParticipantActivity> item)
    {
        item.ToTable("appointment_participant_activities"); item.HasKey(row => row.Id);
        item.Property(row => row.Type).HasConversion<string>().HasMaxLength(20);
        item.HasIndex(row => new { row.ParticipantId, row.Type }).IsUnique();
        item.HasOne<AppointmentParticipant>().WithMany().HasForeignKey(row => row.ParticipantId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.MemberId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<ClientContact>().WithMany().HasForeignKey(row => row.ContactId).OnDelete(DeleteBehavior.Restrict);
    }
}

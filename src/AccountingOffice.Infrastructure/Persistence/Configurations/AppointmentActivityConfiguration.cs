using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentActivityConfiguration : IEntityTypeConfiguration<AppointmentActivity>
{
    public void Configure(EntityTypeBuilder<AppointmentActivity> item)
    {
        item.ToTable("appointment_activities");
        item.HasKey(row => row.Id);
        item.Property(row => row.Type).HasConversion<string>().HasMaxLength(20);
        item.Ignore(row => row.ActorId);
        item.Ignore(row => row.ActorKind);
        item.HasIndex(row => new { row.AppointmentId, row.Type }).IsUnique();
        item.HasOne<Appointment>().WithMany().HasForeignKey(row => row.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(row => row.MemberId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<ClientContact>().WithMany().HasForeignKey(row => row.ContactId).OnDelete(DeleteBehavior.Restrict);
    }
}

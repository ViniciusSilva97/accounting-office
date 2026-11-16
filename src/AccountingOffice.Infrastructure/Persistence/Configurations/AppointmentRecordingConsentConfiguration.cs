using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentRecordingConsentConfiguration : IEntityTypeConfiguration<AppointmentRecordingConsent>
{
    public void Configure(EntityTypeBuilder<AppointmentRecordingConsent> item)
    {
        item.ToTable("appointment_recording_consents"); item.HasKey(row => row.Id);
        item.Property(row => row.Id).ValueGeneratedNever();
        item.Property(row => row.State).HasConversion<string>().HasMaxLength(20);
        item.Property(row => row.Cancellation).HasConversion<string>().HasMaxLength(30);
        item.Property(row => row.PolicyVersion).HasMaxLength(80); item.Property(row => row.PolicyText).HasMaxLength(2000);
        item.Property(row => row.RosterKey).HasMaxLength(1024);
        foreach (var name in new[] { nameof(AppointmentRecordingConsent.AppointmentId), nameof(AppointmentRecordingConsent.OfficeId),
            nameof(AppointmentRecordingConsent.ClientId), nameof(AppointmentRecordingConsent.RequestedById), nameof(AppointmentRecordingConsent.RequestedAt),
            nameof(AppointmentRecordingConsent.ExpiresAt), nameof(AppointmentRecordingConsent.PolicyVersion), nameof(AppointmentRecordingConsent.PolicyText),
            nameof(AppointmentRecordingConsent.RosterKey) }) item.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        item.HasIndex(row => row.AppointmentId).IsUnique().HasFilter("\"State\" <> 'Cancelled'");
        item.HasMany(row => row.Participants).WithOne().HasForeignKey(row => row.RequestId).OnDelete(DeleteBehavior.Restrict);
        item.Navigation(row => row.Participants).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class AppointmentRecordingConfirmationConfiguration : IEntityTypeConfiguration<AppointmentRecordingConfirmation>
{
    public void Configure(EntityTypeBuilder<AppointmentRecordingConfirmation> item)
    {
        item.ToTable("appointment_recording_confirmations"); item.HasKey(row => row.Id);
        item.Property(row => row.Id).ValueGeneratedNever(); item.Ignore(row => row.ActorId);
        item.Property(row => row.Kind).HasConversion<string>().HasMaxLength(20); item.Property(row => row.Name).HasMaxLength(180);
        foreach (var name in new[] { nameof(AppointmentRecordingConfirmation.RequestId), nameof(AppointmentRecordingConfirmation.AppointmentId),
            nameof(AppointmentRecordingConfirmation.OfficeId), nameof(AppointmentRecordingConfirmation.ClientId), nameof(AppointmentRecordingConfirmation.Kind),
            nameof(AppointmentRecordingConfirmation.MemberId), nameof(AppointmentRecordingConfirmation.ContactId), nameof(AppointmentRecordingConfirmation.InvitationId),
            nameof(AppointmentRecordingConfirmation.Name) }) item.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
    }
}

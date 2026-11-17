using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentRecordingCaptureConfiguration : IEntityTypeConfiguration<AppointmentRecordingCapture>
{
    public void Configure(EntityTypeBuilder<AppointmentRecordingCapture> item)
    {
        item.ToTable("appointment_recording_captures"); item.HasKey(c => c.Id); item.Property(c => c.Id).ValueGeneratedNever();
        item.HasAlternateKey(c => new { c.Id, c.OfficeId, c.ClientId, c.AppointmentId }).HasName("AK_recording_capture_scope");
        item.Property(c => c.State).HasConversion<string>().HasMaxLength(30);
        item.Property(c => c.Guards).HasMaxLength(12000); item.Property(c => c.ConnectionId).HasMaxLength(128);
        item.Property(c => c.PresenceVersion).HasMaxLength(64); item.Property(c => c.ManifestHash).HasMaxLength(64);
        foreach (var name in new[] { nameof(AppointmentRecordingCapture.ConsentId), nameof(AppointmentRecordingCapture.AppointmentId),
            nameof(AppointmentRecordingCapture.OfficeId), nameof(AppointmentRecordingCapture.ClientId), nameof(AppointmentRecordingCapture.RecorderUserId),
            nameof(AppointmentRecordingCapture.RecorderMemberId), nameof(AppointmentRecordingCapture.ConnectionId), nameof(AppointmentRecordingCapture.PresenceVersion),
            nameof(AppointmentRecordingCapture.Guards), nameof(AppointmentRecordingCapture.StartedAt), nameof(AppointmentRecordingCapture.EndsAt) })
            item.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        item.HasIndex(c => c.AppointmentId).IsUnique().HasFilter("\"State\" IN ('Capturing', 'Closing')");
    }
}
internal sealed class AppointmentRecordingChunkConfiguration : IEntityTypeConfiguration<AppointmentRecordingChunk>
{
    public void Configure(EntityTypeBuilder<AppointmentRecordingChunk> item)
    {
        item.ToTable("appointment_recording_chunks"); item.HasKey(c => new { c.CaptureId, c.Sequence });
        item.Property(c => c.Hash).HasMaxLength(64);
        foreach (var property in item.Metadata.GetProperties()) property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
    }
}


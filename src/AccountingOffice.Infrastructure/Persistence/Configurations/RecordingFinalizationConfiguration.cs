using AccountingOffice.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class RecordingFinalizationConfiguration : IEntityTypeConfiguration<RecordingFinalization>
{
    public void Configure(EntityTypeBuilder<RecordingFinalization> item)
    {
        item.ToTable("recording_finalizations");
        item.HasKey(j => j.Id);
        item.Property(j => j.Id).ValueGeneratedNever();
        item.Property(j => j.State).HasConversion<string>().HasMaxLength(30);
        item.Property(j => j.Failure).HasConversion<string>().HasMaxLength(30);
        item.Property(j => j.ManifestHash).HasMaxLength(64);
        item.Property(j => j.MediaHash).HasMaxLength(64);
        item.Property(j => j.DecoderBuildHash).HasMaxLength(64);
        item.Property(j => j.ValidationPolicy).HasMaxLength(64);
        item.HasOne<AppointmentRecordingCapture>().WithMany()
            .HasForeignKey(j => new { j.Id, j.OfficeId, j.ClientId, j.AppointmentId })
            .HasPrincipalKey(c => new { c.Id, c.OfficeId, c.ClientId, c.AppointmentId }).OnDelete(DeleteBehavior.Restrict);
        foreach (var name in new[] { nameof(RecordingFinalization.OfficeId), nameof(RecordingFinalization.ClientId),
            nameof(RecordingFinalization.AppointmentId), nameof(RecordingFinalization.SourceBytes), nameof(RecordingFinalization.SourceChunks),
            nameof(RecordingFinalization.ManifestHash), nameof(RecordingFinalization.ValidationPolicy), nameof(RecordingFinalization.MaximumDurationMilliseconds), nameof(RecordingFinalization.CreatedAt) })
            item.Property(name).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        item.HasIndex(j => new { j.State, j.NextAttemptAt });
    }
}

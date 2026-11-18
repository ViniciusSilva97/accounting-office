using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class RecordingRemovalConfiguration : IEntityTypeConfiguration<RecordingRemoval>
{
    public void Configure(EntityTypeBuilder<RecordingRemoval> item)
    {
        item.ToTable("recording_removals"); item.HasKey(r => r.Id); item.Property(r => r.Id).ValueGeneratedNever();
        item.Property(r => r.Reason).HasConversion<string>().HasMaxLength(30);
        item.Property(r => r.Failure).HasConversion<string>().HasMaxLength(30);
        item.HasOne<AppointmentRecordingCapture>().WithMany()
            .HasForeignKey(r => new { r.Id, r.OfficeId, r.ClientId, r.AppointmentId })
            .HasPrincipalKey(c => new { c.Id, c.OfficeId, c.ClientId, c.AppointmentId }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(r => r.RequestedByMemberId).OnDelete(DeleteBehavior.Restrict);
        item.HasIndex(r => new { r.RemovedAt, r.NextAttemptAt });
        foreach (var property in item.Metadata.GetProperties().Where(p => p.Name is not
            (nameof(RecordingRemoval.RemovedAt) or nameof(RecordingRemoval.NextAttemptAt) or nameof(RecordingRemoval.Attempts) or nameof(RecordingRemoval.Failure))))
            property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
    }
}

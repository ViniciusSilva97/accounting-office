using AccountingOffice.Domain.Appointments;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class RecordingAccessGrantConfiguration : IEntityTypeConfiguration<RecordingAccessGrant>
{
    public void Configure(EntityTypeBuilder<RecordingAccessGrant> item)
    {
        item.ToTable("recording_access_grants"); item.HasKey(g => g.Id);
        item.HasOne<RecordingFinalization>().WithMany().HasForeignKey(g => new { g.RecordingId, g.ClientId })
            .HasPrincipalKey(r => new { r.Id, r.ClientId }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<ClientContact>().WithMany().HasForeignKey(g => new { g.ContactId, g.ClientId })
            .HasPrincipalKey(c => new { c.Id, c.ClientId }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(g => g.GrantedByMemberId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(g => g.RevokedByMemberId).OnDelete(DeleteBehavior.Restrict);
        item.HasIndex(g => new { g.RecordingId, g.ContactId }).IsUnique().HasFilter("\"RevokedAt\" IS NULL");
        foreach (var property in item.Metadata.GetProperties().Where(p => p.Name is not
            (nameof(RecordingAccessGrant.RevokedAt) or nameof(RecordingAccessGrant.RevokedByMemberId))))
            property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
    }
}

internal sealed class RecordingAccessActivityConfiguration : IEntityTypeConfiguration<RecordingAccessActivity>
{
    public void Configure(EntityTypeBuilder<RecordingAccessActivity> item)
    {
        item.ToTable("recording_access_activities"); item.HasKey(a => a.Id);
        item.Property(a => a.Type).HasConversion<string>().HasMaxLength(30);
        item.HasOne<AppointmentRecordingCapture>().WithMany().HasForeignKey(a => a.RecordingId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<TeamMember>().WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<ClientContact>().WithMany().HasForeignKey(a => a.ContactId).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<RecordingAccessGrant>().WithMany().HasForeignKey(a => a.GrantId).OnDelete(DeleteBehavior.Restrict);
        item.HasIndex(a => new { a.RecordingId, a.OccurredAt });
        foreach (var property in item.Metadata.GetProperties()) property.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
    }
}

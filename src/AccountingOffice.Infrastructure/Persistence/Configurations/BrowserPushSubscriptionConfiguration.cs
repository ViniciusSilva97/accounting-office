using AccountingOffice.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Configurations;

internal sealed class BrowserPushSubscriptionConfiguration : IEntityTypeConfiguration<BrowserPushSubscription>
{
    public void Configure(EntityTypeBuilder<BrowserPushSubscription> push)
    {
        push.ToTable("browser_push_subscriptions");
        push.HasKey(item => item.Id);
        push.Property(item => item.EndpointHash).HasMaxLength(64).IsRequired();
        push.Property(item => item.ProtectedData).IsRequired();
        push.HasIndex(item => item.EndpointHash).IsUnique();
        push.HasIndex(item => item.NextAttemptAt);
        push.HasIndex(item => item.UserId);
        push.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

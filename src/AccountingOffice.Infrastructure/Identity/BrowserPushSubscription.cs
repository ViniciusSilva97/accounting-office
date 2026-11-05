namespace AccountingOffice.Infrastructure.Identity;

public sealed class BrowserPushSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string EndpointHash { get; set; } = string.Empty;
    public string ProtectedData { get; set; } = string.Empty;
    public DateTimeOffset? LastAlertAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int Failures { get; set; }
}

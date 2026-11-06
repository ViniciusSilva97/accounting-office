namespace AccountingOffice.Infrastructure.Identity;

public sealed class PortalMessageRead
{
    public Guid UserId { get; set; }
    public Guid EntryId { get; set; }
    public DateTimeOffset ReadAt { get; set; }
}

namespace AccountingOffice.Infrastructure.Identity;

public sealed class LiveMessageReceipt
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ClientId { get; set; }
    public Guid ConversationId { get; set; }
    public string MessageHash { get; set; } = string.Empty;
}

using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Clients;

public sealed class ClientPortalInvitation : Entity
{
    private ClientPortalInvitation()
    {
    }

    internal ClientPortalInvitation(
        Guid officeId,
        Guid clientId,
        Guid contactId,
        Guid createdBy,
        string tokenHash,
        DateTimeOffset expiresAt,
        DateTimeOffset now)
    {
        OfficeId = officeId;
        ClientId = clientId;
        ContactId = contactId;
        CreatedBy = createdBy;
        TokenHash = Required(tokenHash, "O hash do convite é obrigatório.");
        ExpiresAt = expiresAt;
        CreatedAt = now;
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid ContactId { get; private set; }
    public Guid CreatedBy { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public void EnsureUsable(DateTimeOffset now)
    {
        if (ConsumedAt is not null)
        {
            throw new DomainConflictException("Este convite já foi utilizado.");
        }

        if (ExpiresAt <= now)
        {
            throw new DomainValidationException("Este convite expirou.");
        }
    }

    public void Consume(DateTimeOffset now)
    {
        EnsureUsable(now);
        ConsumedAt = now;
    }

    private static string Required(string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        return value.Trim();
    }
}


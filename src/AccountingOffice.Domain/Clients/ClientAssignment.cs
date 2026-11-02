using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Clients;

public sealed class ClientAssignment : Entity
{
    private ClientAssignment()
    {
    }

    internal ClientAssignment(
        Guid clientId,
        Guid userId,
        AccessLevel accessLevel,
        Guid assignedBy,
        DateTimeOffset assignedAt)
    {
        ClientId = clientId;
        UserId = userId;
        AccessLevel = accessLevel;
        AssignedBy = assignedBy;
        AssignedAt = assignedAt;
    }

    internal void Revoke(DateTimeOffset now)
    {
        RevokedAt ??= now;
    }

    public Guid ClientId { get; private set; }
    public Guid UserId { get; private set; }
    public AccessLevel AccessLevel { get; private set; }
    public Guid AssignedBy { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
}

using System.Text.Json;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Audit;

public sealed class AuditEvent : Entity
{
    private AuditEvent()
    {
    }

    public AuditEvent(
        Guid officeId,
        Guid actorId,
        Guid? clientId,
        string action,
        string objectType,
        Guid objectId,
        object? metadata,
        DateTimeOffset occurredAt)
    {
        OfficeId = officeId;
        ActorId = actorId;
        ClientId = clientId;
        Action = action;
        ObjectType = objectType;
        ObjectId = objectId;
        MetadataJson = JsonSerializer.Serialize(metadata ?? new { });
        OccurredAt = occurredAt;
    }

    public Guid OfficeId { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid? ClientId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string ObjectType { get; private set; } = string.Empty;
    public Guid ObjectId { get; private set; }
    public string MetadataJson { get; private set; } = "{}";
    public DateTimeOffset OccurredAt { get; private set; }
}


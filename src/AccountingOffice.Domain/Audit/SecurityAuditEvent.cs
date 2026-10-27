using System.Text.Json;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Audit;

public sealed class SecurityAuditEvent : Entity
{
    private SecurityAuditEvent()
    {
    }

    public SecurityAuditEvent(
        Guid officeId,
        Guid userId,
        string action,
        object? metadata,
        DateTimeOffset occurredAt)
    {
        OfficeId = officeId;
        UserId = userId;
        Action = Required(action, 100, "A ação de segurança é obrigatória.");
        MetadataJson = JsonSerializer.Serialize(metadata ?? new { });
        OccurredAt = occurredAt;
    }

    public Guid OfficeId { get; private set; }
    public Guid UserId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string MetadataJson { get; private set; } = "{}";
    public DateTimeOffset OccurredAt { get; private set; }

    private static string Required(string value, int maxLength, string message)
    {
        var normalized = value.Trim();
        if (normalized.Length is 0 || normalized.Length > maxLength)
        {
            throw new DomainValidationException(message);
        }

        return normalized;
    }
}


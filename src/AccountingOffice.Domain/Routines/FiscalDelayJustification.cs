using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalDelayJustification : Entity
{
    public const int MaxReasonLength = 1000;

    private FiscalDelayJustification()
    {
    }

    internal FiscalDelayJustification(Guid id, Guid routineId, Guid recordedById,
        string reason, DateOnly dueDate, DateTimeOffset recordedAt) : base(id)
    {
        RoutineId = routineId;
        RecordedById = recordedById;
        Reason = reason;
        DueDate = dueDate;
        RecordedAt = recordedAt;
    }

    public Guid RoutineId { get; private set; }
    public Guid RecordedById { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateOnly DueDate { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    public static string NormalizeReason(string? reason)
    {
        var normalized = reason?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxReasonLength)
            throw new DomainValidationException("Informe o motivo do atraso com até 1.000 caracteres.");
        return normalized;
    }
}

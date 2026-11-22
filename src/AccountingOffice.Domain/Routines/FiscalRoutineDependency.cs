using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalRoutineDependency : Entity
{
    private FiscalRoutineDependency() { }

    public FiscalRoutineDependency(Guid id, Guid officeId, Guid clientId, Guid routineId,
        DateOnly period, Guid prerequisiteId, DateOnly prerequisitePeriod, Guid actorId,
        string reason, DateTimeOffset now) : base(id)
    {
        if (new[] { id, officeId, clientId, routineId, prerequisiteId, actorId }.Any(x => x == Guid.Empty)
            || routineId == prerequisiteId || period.Day != 1 || prerequisitePeriod.Day != 1
            || prerequisitePeriod >= period)
            throw new DomainValidationException("Vincule uma competência anterior do mesmo cliente.");
        Reason = NormalizeReason(reason);
        OfficeId = officeId; ClientId = clientId; RoutineId = routineId; Period = period;
        PrerequisiteId = prerequisiteId; PrerequisitePeriod = prerequisitePeriod;
        CreatedById = actorId; CreatedAt = now;
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid RoutineId { get; private set; }
    public DateOnly Period { get; private set; }
    public Guid PrerequisiteId { get; private set; }
    public DateOnly PrerequisitePeriod { get; private set; }
    public Guid CreatedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string Reason { get; private set; } = "";
    public Guid? CancelledById { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancellationReason { get; private set; }

    public bool Cancel(Guid actorId, string reason, DateTimeOffset now)
    {
        if (actorId == Guid.Empty) throw new DomainValidationException("Membro indisponível.");
        var normalized = NormalizeReason(reason);
        if (CancelledAt.HasValue)
        {
            if (CancelledById != actorId || CancellationReason != normalized)
                throw new DomainConflictException("O vínculo já foi cancelado. Consulte o histórico.");
            return false;
        }
        CancelledById = actorId; CancelledAt = now; CancellationReason = normalized;
        return true;
    }

    public static string NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            throw new DomainValidationException("Informe uma justificativa de até 1000 caracteres.");
        return reason.Trim();
    }
}

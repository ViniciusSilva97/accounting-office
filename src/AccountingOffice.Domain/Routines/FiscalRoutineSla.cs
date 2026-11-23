using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public enum FiscalSlaStatus { Tracking, Overdue, Met, Breached, Cancelled }

public sealed class FiscalRoutineSla : Entity
{
    private FiscalRoutineSla() { }
    public FiscalRoutineSla(Guid routineId, Guid officeId, Guid clientId, Guid actorId,
        DateTimeOffset dueAt, string timezoneId, string reason, DateTimeOffset now) : base(routineId)
    {
        if (new[] { routineId, officeId, clientId, actorId }.Any(x => x == Guid.Empty))
            throw new DomainValidationException("Informe uma rotina e autoria válidas.");
        Validate(dueAt, timezoneId);
        Reason = NormalizeReason(reason); DueAt = dueAt.ToUniversalTime(); TimezoneId = timezoneId;
        OfficeId = officeId; ClientId = clientId; CreatedById = actorId; CreatedAt = now;
        Changed(actorId, now);
    }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid CreatedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset DueAt { get; private set; }
    public string TimezoneId { get; private set; } = "";
    public string Reason { get; private set; } = "";
    public int Version { get; private set; }
    public bool IsCancelled { get; private set; }
    public DateTimeOffset? ReleasedAt { get; private set; }
    public Guid? ReleasedById { get; private set; }
    public Guid UpdatedById { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public FiscalSlaStatus Status(DateTimeOffset now) => IsCancelled ? FiscalSlaStatus.Cancelled
        : ReleasedAt is { } released ? released <= DueAt ? FiscalSlaStatus.Met : FiscalSlaStatus.Breached
        : now > DueAt ? FiscalSlaStatus.Overdue : FiscalSlaStatus.Tracking;

    public bool Plan(Guid actorId, DateTimeOffset dueAt, string timezoneId, string reason, DateTimeOffset now)
    {
        RequireActor(actorId); EnsureOpen(); Validate(dueAt, timezoneId);
        var normalized = NormalizeReason(reason);
        if (!IsCancelled && DueAt == dueAt && TimezoneId == timezoneId) return false;
        DueAt = dueAt.ToUniversalTime(); TimezoneId = timezoneId; Reason = normalized; IsCancelled = false;
        Changed(actorId, now); return true;
    }
    public bool Cancel(Guid actorId, string reason, DateTimeOffset now)
    {
        RequireActor(actorId); EnsureOpen(); var normalized = NormalizeReason(reason);
        if (IsCancelled)
        {
            if (UpdatedById != actorId || Reason != normalized)
                throw new DomainConflictException("O SLA já foi cancelado. Consulte seu histórico.");
            return false;
        }
        IsCancelled = true; Reason = normalized; Changed(actorId, now); return true;
    }
    public bool Release(Guid actorId, DateTimeOffset now)
    {
        RequireActor(actorId);
        if (ReleasedAt.HasValue || IsCancelled) return false;
        ReleasedAt = now.ToUniversalTime(); ReleasedById = actorId;
        Reason = "Resultado registrado na liberação fiscal";
        Changed(actorId, now); return true;
    }
    public static string NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            throw new DomainValidationException("Informe uma justificativa de até 1000 caracteres.");
        return reason.Trim();
    }
    private static void Validate(DateTimeOffset dueAt, string timezoneId)
    {
        if (dueAt.Year is < 2 or > 9998 || dueAt.Offset != TimeSpan.Zero
            || string.IsNullOrWhiteSpace(timezoneId) || timezoneId.Length > 100)
            throw new DomainValidationException("Informe um prazo UTC e um fuso válidos para o SLA.");
    }
    private void EnsureOpen()
    {
        if (ReleasedAt.HasValue) throw new DomainConflictException("A liberação já registrou o resultado do SLA.");
    }
    private static void RequireActor(Guid id)
    {
        if (id == Guid.Empty) throw new DomainValidationException("Membro indisponível.");
    }
    private void Changed(Guid actorId, DateTimeOffset now)
    {
        Version = checked(Version + 1); UpdatedById = actorId; UpdatedAt = now;
    }
}

using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public enum FiscalObligationStatus { Pending, Completed, Cancelled }

public sealed class FiscalObligation : Entity
{
    private FiscalObligation() { }
    public FiscalObligation(Guid id, Guid officeId, Guid clientId, Guid actorId, DateOnly period,
        string title, DateOnly dueDate, Guid? assigneeId, string? reference, DateTimeOffset now) : base(id)
    {
        if (id == Guid.Empty || officeId == Guid.Empty || clientId == Guid.Empty || actorId == Guid.Empty
            || period.Day != 1 || period == DateOnly.MinValue || period.Year > 9998)
            throw new DomainValidationException("Informe identificação e competência mensal válidas.");
        OfficeId = officeId; ClientId = clientId; Period = period;
        CreatedById = actorId; CreatedAt = now;
        SetFields(title, dueDate, assigneeId, reference);
        Changed(actorId, now);
    }
    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public string Title { get; private set; } = "";
    public DateOnly DueDate { get; private set; }
    public Guid? AssigneeId { get; private set; }
    public string Reference { get; private set; } = "";
    public FiscalObligationStatus Status { get; private set; }
    public int Version { get; private set; }
    public Guid CreatedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid UpdatedById { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool Matches(string? title, DateOnly dueDate, Guid? assigneeId, string? reference) =>
        Title == title?.Trim() && DueDate == dueDate && AssigneeId == assigneeId && Reference == (reference?.Trim() ?? "");
    public bool Edit(Guid actorId, string title, DateOnly dueDate, Guid? assigneeId, string? reference, string reason, DateTimeOffset now)
    {
        RequireActor(actorId);
        if (Status != FiscalObligationStatus.Pending)
            throw new DomainConflictException("Reabra a obrigação antes de alterar seu planejamento.");
        ValidateFields(title, dueDate, assigneeId, reference);
        if (Matches(title, dueDate, assigneeId, reference)) return false;
        NormalizeReason(reason);
        SetFields(title, dueDate, assigneeId, reference); Changed(actorId, now); return true;
    }
    public bool Transition(Guid actorId, FiscalObligationStatus status, string reason, DateTimeOffset now)
    {
        RequireActor(actorId);
        if (!Enum.IsDefined(status)) throw new DomainValidationException("Selecione uma situação válida.");
        NormalizeReason(reason);
        if (status == Status) return false;
        if (Status != FiscalObligationStatus.Pending && status != FiscalObligationStatus.Pending)
            throw new DomainConflictException("Reabra a obrigação antes de mudar entre conclusão e cancelamento.");
        Status = status; Changed(actorId, now); return true;
    }
    public static string NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            throw new DomainValidationException("Informe um motivo ou comprovante de até 1000 caracteres.");
        return reason.Trim();
    }
    public static void ValidateFields(string title, DateOnly dueDate, Guid? assigneeId, string? reference)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 160 || dueDate == DateOnly.MinValue
            || dueDate.Year > 9998 || assigneeId == Guid.Empty || (reference?.Trim().Length ?? 0) > 500)
            throw new DomainValidationException("Informe título de até 160 caracteres, vencimento, responsável e referência válidos.");
    }
    private void SetFields(string title, DateOnly dueDate, Guid? assigneeId, string? reference)
    {
        ValidateFields(title, dueDate, assigneeId, reference);
        Title = title.Trim(); DueDate = dueDate; AssigneeId = assigneeId; Reference = reference?.Trim() ?? "";
    }
    private void Changed(Guid actorId, DateTimeOffset now)
    {
        RequireActor(actorId);
        Version = checked(Version + 1); UpdatedById = actorId; UpdatedAt = now;
    }
    private static void RequireActor(Guid id)
    { if (id == Guid.Empty) throw new DomainValidationException("Ator indisponível para registrar a alteração."); }
}

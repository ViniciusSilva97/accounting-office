using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalRoutineEvidence : Entity
{
    private FiscalRoutineEvidence() { }

    private FiscalRoutineEvidence(Guid id, Guid routineId, Guid versionId, Guid actorId, DateTimeOffset now) : base(id)
    {
        RoutineId = routineId;
        VersionId = versionId;
        RecordedById = actorId;
        RecordedAt = now;
    }

    public Guid RoutineId { get; private set; }
    public Guid VersionId { get; private set; }
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public Guid? RemovedById { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }

    public static FiscalRoutineEvidence Record(Guid id, FiscalRoutine routine, ClientDocument document,
        ClientDocumentVersion version, Guid actorId, DateTimeOffset now)
    {
        if (id == Guid.Empty || actorId == Guid.Empty)
            throw new DomainValidationException("Atualize a página para registrar a evidência.");
        if (routine.IsComplete)
            throw new DomainValidationException("A rotina já foi liberada; suas evidências não podem ser alteradas.");
        if (document.OfficeId != routine.OfficeId || document.ClientId != routine.ClientId
            || document.Category != ClientDocumentCategory.Fiscal || document.Competence != routine.Period
            || version.DocumentId != document.Id)
            throw new DomainValidationException("Selecione uma versão de documento fiscal desta competência e cliente.");

        return new FiscalRoutineEvidence(id, routine.Id, version.Id, actorId, now);
    }

    public bool Withdraw(FiscalRoutine routine, Guid actorId, DateTimeOffset now)
    {
        if (routine.Id != RoutineId || actorId == Guid.Empty)
            throw new DomainValidationException("A evidência não pertence a esta rotina ou o autor é inválido.");
        if (RemovedAt.HasValue)
            return false;
        if (routine.IsComplete)
            throw new DomainValidationException("A rotina já foi liberada; suas evidências não podem ser alteradas.");

        RemovedById = actorId;
        RemovedAt = now;
        return true;
    }
}


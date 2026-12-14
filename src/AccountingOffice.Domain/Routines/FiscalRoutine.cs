using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Routines;

public enum FiscalRoutineStep
{
    ReviewDocuments = 0,
    ResolvePendingItems = 1,
    ReleaseForExternalProcessing = 2,
}

public sealed class FiscalRoutine : Entity
{
    // Each routine owns its ordered snapshot. New definitions must create a new version.
    private int[] _stepOrder = [0, 1, 2];

    private FiscalRoutine()
    {
    }

    public FiscalRoutine(Guid officeId, Guid clientId, DateOnly period, FiscalChecklist? checklist = null,
        FiscalChecklistRevision? revision = null, FiscalTemplateRevision? templateRevision = null)
    {
        if (period.Day != 1)
            throw new DomainValidationException("Informe uma competência mensal.");

        OfficeId = officeId;
        ClientId = clientId;
        Period = period;
        if (revision is not null && revision.OfficeId != officeId)
            throw new DomainValidationException("O modelo fiscal pertence a outro escritório.");
        if (templateRevision is not null && (templateRevision.OfficeId != officeId
            || templateRevision.EffectiveFrom > period || revision is not null))
            throw new DomainValidationException("Selecione uma única origem fiscal válida para o escritório e a competência.");
        ChecklistRevisionId = revision?.Id;
        TemplateRevisionId = templateRevision?.Id;
        var titles = templateRevision?.GetChecklist() ?? revision?.GetChecklist() ?? checklist ?? FiscalChecklist.Default;
        ReviewTitle = titles.ReviewTitle;
        PendingTitle = titles.PendingTitle;
        ReleaseTitle = titles.ReleaseTitle;
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public int CompletedSteps { get; private set; }
    public Guid? ChecklistRevisionId { get; private set; }
    public Guid? TemplateRevisionId { get; private set; }
    public int WorkflowVersion { get; private set; } = 1;
    public int TotalSteps { get; private set; } = 3;
    public IReadOnlyList<FiscalRoutineStep> Steps => Array.AsReadOnly(
        Array.ConvertAll(_stepOrder, value => (FiscalRoutineStep)value));

    public int StepPosition(FiscalRoutineStep step)
    {
        var position = Array.IndexOf(_stepOrder, (int)step);
        if (!Enum.IsDefined(step) || position < 0)
            throw new DomainValidationException("Etapa fiscal inválida.");
        return position;
    }
    public string ReviewTitle { get; private set; } = FiscalChecklist.DefaultReviewTitle;
    public string PendingTitle { get; private set; } = FiscalChecklist.DefaultPendingTitle;
    public string ReleaseTitle { get; private set; } = FiscalChecklist.DefaultReleaseTitle;
    public FiscalChecklist GetChecklist() => new(ReviewTitle, PendingTitle, ReleaseTitle);

    public DateOnly? DueDate { get; private set; }
    public Guid? AssigneeId { get; private set; }
    public Guid? ReviewerId { get; private set; }
    public bool IsComplete => CompletedSteps == TotalSteps;
    public DateTimeOffset? ExternalProcessedAt { get; private set; }
    public Guid? ExternalProcessedById { get; private set; }
    public string? ExternalProcessingReference { get; private set; }

    public bool RecordExternalProcessing(Guid actorId, string? reference, DateTimeOffset now)
    {
        if (!IsComplete)
            throw new DomainValidationException("Libere a rotina antes de registrar a apuração externa.");
        if (actorId == Guid.Empty)
            throw new DomainValidationException("Identifique o responsável pelo registro da apuração.");

        var normalized = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (normalized?.Length > 120)
            throw new DomainValidationException("Informe uma referência com até 120 caracteres.");

        if (ExternalProcessedAt is not null)
        {
            if (normalized != ExternalProcessingReference)
                throw new DomainConflictException("A apuração externa já foi registrada com outra referência.");

            return false;
        }

        ExternalProcessedAt = now;
        ExternalProcessedById = actorId;
        ExternalProcessingReference = normalized;
        return true;
    }

    public FiscalDelayJustification JustifyDelay(Guid justificationId, Guid actorId, string? reason,
        DateOnly today, DateTimeOffset now)
    {
        if (justificationId == Guid.Empty || actorId == Guid.Empty)
            throw new DomainValidationException("Atualize a página antes de registrar a justificativa.");
        if (IsComplete || DueDate is not { } due || due >= today)
            throw new DomainValidationException("A justificativa exige uma rotina aberta com prazo interno vencido.");
        return new FiscalDelayJustification(justificationId, Id, actorId,
            FiscalDelayJustification.NormalizeReason(reason), due, now);
    }

    public bool Plan(Guid? assigneeId, DateOnly? dueDate)
    {
        if (ReviewerId.HasValue && assigneeId == ReviewerId)
            throw new DomainValidationException("O responsável e o revisor devem ser pessoas diferentes.");
        if (AssigneeId == assigneeId && DueDate == dueDate)
            return false;

        AssigneeId = assigneeId;
        DueDate = dueDate;
        return true;
    }

    public bool AssignReviewer(Guid? reviewerId)
    {
        if (reviewerId == Guid.Empty)
            throw new DomainValidationException("Selecione um revisor válido.");
        if (reviewerId.HasValue && reviewerId == AssigneeId)
            throw new DomainValidationException("O responsável e o revisor devem ser pessoas diferentes.");
        if (ReviewerId == reviewerId)
            return false;
        if (IsComplete)
            throw new DomainValidationException("A rotina já foi liberada; seu revisor não pode ser alterado.");

        ReviewerId = reviewerId;
        return true;
    }

    public FiscalPendingItem OpenPendingItem(Guid itemId, string? title, DateTimeOffset openedAt)
    {
        if (IsComplete)
            throw new DomainValidationException("A rotina já foi liberada para apuração externa.");
        if (itemId == Guid.Empty)
            throw new DomainValidationException("Atualize a página antes de registrar a pendência.");

        return new FiscalPendingItem(itemId, Id, FiscalPendingItem.NormalizeTitle(title), openedAt);
    }

    public bool Complete(FiscalRoutineStep step, bool hasOpenPendingItems, Guid? actorId = null)
    {
        var position = StepPosition(step);
        if (position < CompletedSteps)
            return false;

        if (position != CompletedSteps)
            throw new DomainValidationException("Conclua as etapas anteriores antes de avançar.");

        if (step != FiscalRoutineStep.ReviewDocuments && hasOpenPendingItems)
            throw new DomainValidationException("Resolva as pendências em aberto antes de avançar.");

        if (step == FiscalRoutineStep.ReleaseForExternalProcessing && ReviewerId.HasValue && actorId != ReviewerId)
            throw new DomainAuthorizationException("Somente o revisor designado pode liberar esta rotina.");

        CompletedSteps++;
        return true;
    }
}



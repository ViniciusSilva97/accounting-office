using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalChecklistRevision : Entity
{
    private FiscalChecklistRevision() { }

    public FiscalChecklistRevision(TeamMember actor, int revision, FiscalChecklist checklist, DateTimeOffset now)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin)
            throw new DomainAuthorizationException("Somente administradores podem editar o modelo fiscal.");
        if (revision < 1)
            throw new DomainValidationException("Informe uma revisão válida do modelo fiscal.");
        OfficeId = actor.OfficeId;
        Revision = revision;
        RecordedById = actor.Id;
        RecordedAt = now;
        ReviewTitle = checklist.ReviewTitle;
        PendingTitle = checklist.PendingTitle;
        ReleaseTitle = checklist.ReleaseTitle;
    }

    public Guid OfficeId { get; private set; }
    public int Revision { get; private set; }
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public string ReviewTitle { get; private set; } = string.Empty;
    public string PendingTitle { get; private set; } = string.Empty;
    public string ReleaseTitle { get; private set; } = string.Empty;

    public FiscalChecklist GetChecklist() => new(ReviewTitle, PendingTitle, ReleaseTitle);
}

using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalTemplateRevision : Entity
{
    public const int MaxLabelLength = 120;
    private FiscalTemplateRevision() { }

    public FiscalTemplateRevision(TeamMember actor, Guid templateId, FiscalTemplateRevision? previous,
        string? name, string? service, string? profile, DateOnly effectiveFrom,
        FiscalChecklist checklist, DateTimeOffset now)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin)
            throw new DomainAuthorizationException("Somente administradores podem publicar modelos fiscais.");
        if (templateId == Guid.Empty || effectiveFrom.Day != 1 || effectiveFrom == DateOnly.MinValue)
            throw new DomainValidationException("Informe o modelo e a competência inicial válidos.");
        Name = Label(name);
        Service = Label(service);
        Profile = Label(profile);
        if (previous is not null)
        {
            if (previous.OfficeId != actor.OfficeId || previous.TemplateId != templateId)
                throw new DomainValidationException("A revisão anterior pertence a outro modelo ou escritório.");
            if (previous.Service != Service || previous.Profile != Profile)
                throw new DomainValidationException("Para outro serviço ou perfil, crie um novo modelo.");
            if (effectiveFrom <= previous.EffectiveFrom)
                throw new DomainValidationException("A nova revisão deve iniciar em competência posterior à anterior.");
        }
        OfficeId = actor.OfficeId;
        TemplateId = templateId;
        Revision = checked((previous?.Revision ?? 0) + 1);
        EffectiveFrom = effectiveFrom;
        RecordedById = actor.Id;
        RecordedAt = now;
        ReviewTitle = checklist.ReviewTitle;
        PendingTitle = checklist.PendingTitle;
        ReleaseTitle = checklist.ReleaseTitle;
    }

    public Guid OfficeId { get; private set; }
    public Guid TemplateId { get; private set; }
    public int Revision { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Service { get; private set; } = string.Empty;
    public string Profile { get; private set; } = string.Empty;
    public DateOnly EffectiveFrom { get; private set; }
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public string ReviewTitle { get; private set; } = string.Empty;
    public string PendingTitle { get; private set; } = string.Empty;
    public string ReleaseTitle { get; private set; } = string.Empty;
    public FiscalChecklist GetChecklist() => new(ReviewTitle, PendingTitle, ReleaseTitle);

    private static string Label(string? value)
    {
        var label = value?.Trim();
        if (string.IsNullOrWhiteSpace(label) || label.Length > MaxLabelLength)
            throw new DomainValidationException("Informe nome, serviço e perfil com até 120 caracteres cada.");
        return label;
    }
}

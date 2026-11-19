using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalTemplateDraft(Guid TemplateId, int ExpectedRevision, string Name,
    string Service, string Profile, DateOnly EffectiveFrom, FiscalChecklist Checklist);

public sealed record FiscalTemplateSnapshot(Guid Id, Guid TemplateId, int Revision, string Name,
    string Service, string Profile, DateOnly EffectiveFrom, FiscalChecklist Checklist,
    string AuthorName, DateTimeOffset RecordedAt);

public sealed record FiscalTemplateCatalogPage(int Page, bool HasNext,
    IReadOnlyList<FiscalTemplateSnapshot> Templates);

public sealed record FiscalTemplateHistory(TimeZoneInfo TimeZone, int Page, bool HasNext,
    FiscalTemplateSnapshot Latest, IReadOnlyList<FiscalTemplateSnapshot> Revisions);

public interface IFiscalTemplateCatalog
{
    Task<FiscalTemplateCatalogPage> ListAsync(Guid actorId, int page, CancellationToken ct);
    Task<FiscalTemplateHistory> GetAsync(Guid actorId, Guid templateId, int page, CancellationToken ct);
    Task<FiscalTemplateSnapshot> PreviewAsync(Guid actorId, FiscalTemplateDraft draft, CancellationToken ct);
    Task<Guid> PublishAsync(Guid actorId, FiscalTemplateDraft draft, CancellationToken ct);
}

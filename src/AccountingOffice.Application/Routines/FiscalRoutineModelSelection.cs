using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalRoutineModelSelection(Guid? TemplateRevisionId, Guid? ChecklistRevisionId);

public sealed record FiscalRoutineTemplateOrigin(Guid TemplateId, int Revision, string Name,
    string Service, string Profile, DateOnly EffectiveFrom);

public sealed record FiscalRoutineModelOption(Guid TemplateId, string Name, string Service, string Profile,
    int Revision, DateOnly EffectiveFrom);

public sealed record FiscalRoutineModelPreview(FiscalRoutineModelSelection Selection,
    FiscalRoutineTemplateOrigin? Origin, int? StandardRevision, FiscalChecklist Checklist,
    IReadOnlyList<FiscalRoutineModelOption> Options, bool HasMoreOptions, string Filter);

using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalRecurrenceTemplateChoice(Guid? TemplateId);
public sealed record FiscalRecurrenceDraft(int ExpectedVersion, DateOnly NextPeriod, Guid ResponsibleId,
    Guid? TemplateId, bool Enabled, string? Reason);
public sealed record FiscalRecurrenceView(string ClientName, TimeZoneInfo TimeZone, FiscalRecurrence? Recurrence,
    DateOnly Period, FiscalRoutineModelPreview Model, IReadOnlyList<FiscalRoutineAssignee> ResponsibleOptions,
    IReadOnlyList<FiscalRecurrenceRun> Runs, int Page, bool HasNext, IReadOnlyDictionary<Guid, string> Names,
    bool MatchesConfiguration);

public interface IFiscalRecurrenceService
{
    Task<FiscalRecurrenceView> ReadAsync(Guid actorId, Guid clientId, DateOnly? period,
        FiscalRecurrenceTemplateChoice? choice, int page, CancellationToken ct, string? filter = null);
    Task<FiscalRecurrenceView> PreviewAsync(Guid actorId, Guid clientId, FiscalRecurrenceDraft draft, CancellationToken ct);
    Task SaveAsync(Guid actorId, Guid clientId, FiscalRecurrenceDraft draft,
        FiscalRoutineModelSelection selection, CancellationToken ct);
    Task PauseAsync(Guid actorId, Guid clientId, int expectedVersion, CancellationToken ct);
    Task<FiscalRecurrenceRun> ExecuteAsync(Guid actorId, Guid clientId, int expectedVersion,
        DateOnly period, FiscalRoutineModelSelection selection, CancellationToken ct);
}

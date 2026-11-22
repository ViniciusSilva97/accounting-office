using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalAutomationDraft(int RuleVersion, int PreparationVersion, int PolicyVersion,
    int Day, int Hour, int Minute, int MaximumOverdueMonths, string Reason);
public sealed record FiscalAutomationView(FiscalAutomationApprovalView Preparation, FiscalAutomationPolicy? Policy,
    FiscalAutomationAuthorization? Authorization, bool ProcessorEnabled, DateTimeOffset? PreviewDueAt,
    IReadOnlyList<FiscalAutomationRun> Runs, int Page, bool HasNext, bool ConfigurationChanged);

public interface IFiscalAutomationService
{
    Task<FiscalAutomationView> ReadAsync(Guid actorId, Guid clientId, int page, CancellationToken ct);
    Task<FiscalAutomationView> PreviewAsync(Guid actorId, Guid clientId, FiscalAutomationDraft draft, CancellationToken ct);
    Task ActivateAsync(Guid actorId, Guid clientId, FiscalAutomationDraft draft, Guid preparationId,
        FiscalRoutineModelSelection selection, string timezone, bool confirmed, CancellationToken ct);
    Task PauseAsync(Guid actorId, Guid clientId, int version, CancellationToken ct);
}

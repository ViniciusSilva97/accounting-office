using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public sealed record FiscalAutomationApprovalView(FiscalRecurrenceView Configuration,
    IReadOnlyList<FiscalAutomationApproval> History, IReadOnlyDictionary<Guid, string> Names,
    int DecisionVersion, int Page, bool HasNext, bool CanRevoke, bool MatchesCurrentConfiguration, string ReviewMessage);

public interface IFiscalAutomationApprovalService
{
    Task<FiscalAutomationApprovalView> ReadAsync(Guid actorId, Guid clientId, int page, CancellationToken ct);
    Task<FiscalAutomationApprovalView> PreviewAsync(Guid actorId, Guid clientId, int ruleVersion,
        int decisionVersion, string reason, CancellationToken ct);
    Task ApproveAsync(Guid actorId, Guid clientId, int ruleVersion, int decisionVersion,
        FiscalRoutineModelSelection selection, string timezone, string reason, bool confirmed, CancellationToken ct);
    Task RevokeAsync(Guid actorId, Guid clientId, int decisionVersion, string reason, CancellationToken ct);
}

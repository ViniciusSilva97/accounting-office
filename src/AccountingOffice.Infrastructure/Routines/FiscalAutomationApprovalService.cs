using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalAutomationApprovalService(AccountingOfficeDbContext db, IApplicationClock clock,
    IFiscalRecurrenceService recurrence, FiscalRoutineService routines) : IFiscalAutomationApprovalService
{
    public async Task<FiscalAutomationApprovalView> ReadAsync(Guid actorId, Guid clientId, int page, CancellationToken ct)
    {
        if (page is < 1 or > 10000) throw new DomainValidationException("Informe uma página entre 1 e 10000.");
        var view = await recurrence.ReadAsync(actorId, clientId, null, null, 1, ct);
        var rule = view.Recurrence;
        var history = rule is null ? [] : await Decisions(rule).AsNoTracking().OrderByDescending(row => row.Sequence)
            .Skip((page - 1) * 20).Take(21).ToArrayAsync(ct);
        var last = rule is null ? null : await LatestAsync(rule, ct);
        var ids = history.Take(20).SelectMany(row => new[] { row.ActorId, row.ResponsibleId }).Distinct().ToArray();
        var officeId = rule?.OfficeId;
        var names = await db.TeamMembers.AsNoTracking().Where(row => row.OfficeId == officeId && ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.FullName, ct);
        var message = rule is null ? "Configure a recorrência assistida antes de preparar uma autorização."
            : last is null ? "Nenhuma autorização preparada."
            : last.Decision == FiscalAutomationDecision.Revoked ? "Autorização revogada."
            : !last.Matches(rule, view.Model.Selection.TemplateRevisionId, view.Model.Selection.ChecklistRevisionId, view.TimeZone.Id)
                ? "Configuração, competência, modelo ou fuso mudaram. Confira uma nova prévia e aprovação."
                : await EligibilityMessageAsync(rule, last.ActorId, ct);
        return new(view, history.Take(20).ToArray(), names, last?.Sequence ?? 0, page, history.Length > 20, last?.Decision == FiscalAutomationDecision.Approved,
            last?.Decision == FiscalAutomationDecision.Approved && message.Length == 0,
            message.Length == 0 ? "Autorização preparada para a configuração conferida; processador automático ainda não disponível." : message);
    }

    public async Task<FiscalAutomationApprovalView> PreviewAsync(Guid actorId, Guid clientId, int ruleVersion,
        int decisionVersion, string reason, CancellationToken ct)
    {
        var view = await ReadAsync(actorId, clientId, 1, ct);
        var rule = RequireCurrent(view, ruleVersion, decisionVersion);
        await EnsureEligibleAsync(rule, actorId, ct);
        _ = new FiscalAutomationApproval(rule, await AdminAsync(actorId, rule.OfficeId, ct),
            await LatestAsync(rule, ct), FiscalAutomationDecision.Approved,
            view.Configuration.Model.Selection.TemplateRevisionId, view.Configuration.Model.Selection.ChecklistRevisionId,
            view.Configuration.TimeZone.Id, reason, clock.UtcNow);
        return view;
    }

    public async Task ApproveAsync(Guid actorId, Guid clientId, int ruleVersion, int decisionVersion,
        FiscalRoutineModelSelection selection, string timezone, string reason, bool confirmed, CancellationToken ct)
    {
        if (!confirmed) throw new DomainValidationException("Confirme expressamente a preparação da autorização automática.");
        // Authorization before waiting, then fresh authorization and snapshot under the same lock as assisted writes.
        await recurrence.ReadAsync(actorId, clientId, null, null, 1, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await FiscalRecurrenceLock.AcquireAsync(db, clientId, ct);
        var view = await ReadAsync(actorId, clientId, 1, ct);
        var rule = RequireCurrent(view, ruleVersion, decisionVersion);
        if (selection != view.Configuration.Model.Selection || timezone != view.Configuration.TimeZone.Id)
            throw new DomainConflictException("Modelo ou fuso mudaram. Confira uma nova prévia da autorização.");
        await EnsureEligibleAsync(rule, actorId, ct);
        await routines.ValidateRecurrenceSelectionAsync(actorId, clientId, rule.NextPeriod, selection, ct);
        var actor = await AdminAsync(actorId, rule.OfficeId, ct);
        var decision = new FiscalAutomationApproval(rule, actor, await LatestAsync(rule, ct), FiscalAutomationDecision.Approved,
            selection.TemplateRevisionId, selection.ChecklistRevisionId, timezone, reason, clock.UtcNow);
        AddDecision(decision);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task RevokeAsync(Guid actorId, Guid clientId, int decisionVersion, string reason, CancellationToken ct)
    {
        await recurrence.ReadAsync(actorId, clientId, null, null, 1, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await FiscalRecurrenceLock.AcquireAsync(db, clientId, ct);
        var view = await ReadAsync(actorId, clientId, 1, ct);
        var rule = view.Configuration.Recurrence ?? throw new DomainNotFoundException("Recorrência não encontrada.");
        if (decisionVersion != view.DecisionVersion)
            throw new DomainConflictException("A autorização mudou. Reabra a página antes de revogar.");
        var decision = new FiscalAutomationApproval(rule, await AdminAsync(actorId, rule.OfficeId, ct),
            await LatestAsync(rule, ct), FiscalAutomationDecision.Revoked, null, null, view.Configuration.TimeZone.Id, reason, clock.UtcNow);
        AddDecision(decision);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static FiscalRecurrence RequireCurrent(FiscalAutomationApprovalView view, int ruleVersion, int decisionVersion)
    {
        var rule = view.Configuration.Recurrence ?? throw new DomainValidationException("Configure primeiro a recorrência assistida.");
        if (ruleVersion != rule.Version || decisionVersion != view.DecisionVersion)
            throw new DomainConflictException("A recorrência ou a autorização mudou. Confira uma nova prévia.");
        return rule;
    }
    private Task<FiscalAutomationApproval?> LatestAsync(FiscalRecurrence rule, CancellationToken ct) =>
        Decisions(rule).AsNoTracking().OrderByDescending(row => row.Sequence).FirstOrDefaultAsync(ct);
    private IQueryable<FiscalAutomationApproval> Decisions(FiscalRecurrence rule) => db.Set<FiscalAutomationApproval>()
        .Where(row => row.RecurrenceId == rule.Id && row.OfficeId == rule.OfficeId && row.ClientId == rule.ClientId);
    private async Task<TeamMember> AdminAsync(Guid actorId, Guid officeId, CancellationToken ct) =>
        await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(row => row.Id == actorId && row.OfficeId == officeId
            && row.IsActive && row.Role == TeamRole.Admin, ct)
        ?? throw new DomainAuthorizationException("Administrador indisponível para revisar a autorização.");
    private async Task EnsureEligibleAsync(FiscalRecurrence rule, Guid actorId, CancellationToken ct)
    {
        var message = await EligibilityMessageAsync(rule, actorId, ct);
        if (message.Length > 0) throw new DomainValidationException(message);
    }
    private async Task<string> EligibilityMessageAsync(FiscalRecurrence rule, Guid approverId, CancellationToken ct)
    {
        if (rule.Status != FiscalRecurrenceStatus.Active) return "Ative e revise a configuração assistida antes de preparar a autorização.";
        if (!await db.Clients.AsNoTracking().AnyAsync(row => row.Id == rule.ClientId && row.OfficeId == rule.OfficeId
                && (row.Status == ClientStatus.Active || row.Status == ClientStatus.Onboarding), ct))
            return "Cliente indisponível para a autorização.";
        if (!await db.TeamMembers.AsNoTracking().AnyAsync(row => row.Id == approverId && row.OfficeId == rule.OfficeId
                && row.IsActive && row.Role == TeamRole.Admin, ct))
            return "O aprovador perdeu a habilitação administrativa. Outra aprovação é necessária.";
        if (!await db.TeamMembers.AsNoTracking().AnyAsync(row => row.Id == rule.ResponsibleId && row.OfficeId == rule.OfficeId
                && row.IsActive && row.Role != TeamRole.Viewer && (row.Role == TeamRole.Admin || db.ClientAssignments.Any(link =>
                    link.ClientId == rule.ClientId && link.UserId == row.Id && link.RevokedAt == null)), ct))
            return "Responsável indisponível ou sem acesso de alteração ao cliente.";
        return "";
    }
    private void AddDecision(FiscalAutomationApproval decision)
    {
        db.Add(decision);
        db.AuditEvents.Add(new AuditEvent(decision.OfficeId, decision.ActorId, decision.ClientId,
            "fiscal_automation.approval_reviewed", nameof(FiscalAutomationApproval), decision.Id,
            new { decision.Sequence, decision.Decision, decision.ControlVersion, decision.FirstPeriod,
                decision.ResponsibleId, decision.TemplateRevisionId, decision.ChecklistRevisionId,
                decision.Timezone, decision.Policy, decision.PreviousId, decision.Reason }, decision.RecordedAt));
    }
}

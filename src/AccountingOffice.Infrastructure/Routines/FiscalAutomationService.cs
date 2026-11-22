using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalAutomationService(AccountingOfficeDbContext db, IApplicationClock clock,
    IFiscalAutomationApprovalService approvals, FiscalRoutineService routines, IOptions<FiscalAutomationOptions> options) : IFiscalAutomationService
{
    public async Task<FiscalAutomationView> ReadAsync(Guid actorId, Guid clientId, int page, CancellationToken ct)
    {
        if (page is < 1 or > 10000) throw new DomainValidationException("Informe uma página entre 1 e 10000.");
        var preparation = await approvals.ReadAsync(actorId, clientId, 1, ct);
        var rule = preparation.Configuration.Recurrence;
        var policy = rule is null ? null : await db.Set<FiscalAutomationPolicy>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.RecurrenceId == rule.Id && row.OfficeId == rule.OfficeId && row.ClientId == clientId, ct);
        var authorization = policy is null ? null : await db.Set<FiscalAutomationAuthorization>().AsNoTracking()
            .SingleAsync(row => row.Id == policy.AuthorizationId, ct);
        if (authorization is not null)
        {
            var actors = await db.TeamMembers.AsNoTracking().Where(row => row.OfficeId == authorization.OfficeId
                && (row.Id == authorization.AuthorizedById || row.Id == authorization.ResponsibleId))
                .ToDictionaryAsync(row => row.Id, row => row.FullName, ct);
            var names = new Dictionary<Guid, string>(preparation.Names);
            foreach (var actor in actors) names[actor.Key] = actor.Value;
            preparation = preparation with { Names = names };
        }
        var runs = policy is null ? [] : await db.Set<FiscalAutomationRun>().AsNoTracking().Where(row => row.PolicyId == policy.Id)
            .OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id).Skip((page - 1) * 20).Take(21).ToArrayAsync(ct);
        return new(preparation, policy, authorization, options.Value.Enabled, null, runs.Take(20).ToArray(), page,
            runs.Length > 20, policy is not null && (policy.ExpectedControlVersion != rule!.Version
                || authorization!.PreparationId != preparation.History.FirstOrDefault()?.Id
                || authorization.Timezone != preparation.Configuration.TimeZone.Id
                || authorization.TemplateRevisionId != preparation.Configuration.Model.Selection.TemplateRevisionId
                || authorization.ChecklistRevisionId != preparation.Configuration.Model.Selection.ChecklistRevisionId));
    }
    public async Task<FiscalAutomationView> PreviewAsync(Guid actorId, Guid clientId, FiscalAutomationDraft draft, CancellationToken ct)
    {
        var view = await ReadAsync(actorId, clientId, 1, ct);
        var authorization = await BuildAuthorizationAsync(actorId, draft, view, ct);
        return view with { PreviewDueAt = FiscalAutomationSchedule.DueAt(authorization.FirstPeriod, authorization) };
    }
    public async Task ActivateAsync(Guid actorId, Guid clientId, FiscalAutomationDraft draft, Guid preparationId,
        FiscalRoutineModelSelection selection, string timezone, bool confirmed, CancellationToken ct)
    {
        if (!confirmed) throw new DomainValidationException("Confirme expressamente o calendário, os limites e a execução automática.");
        await approvals.ReadAsync(actorId, clientId, 1, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await FiscalRecurrenceLock.AcquireAsync(db, clientId, ct);
        var view = await ReadAsync(actorId, clientId, 1, ct);
        if (preparationId != view.Preparation.History.FirstOrDefault()?.Id || selection != view.Preparation.Configuration.Model.Selection
            || timezone != view.Preparation.Configuration.TimeZone.Id)
            throw new DomainConflictException("Fonte, fuso ou preparação mudaram. Confira nova prévia operacional.");
        var authorization = await BuildAuthorizationAsync(actorId, draft, view, ct);
        await routines.ValidateRecurrenceSelectionAsync(actorId, clientId, authorization.FirstPeriod, selection, ct);
        var policy = await db.Set<FiscalAutomationPolicy>().SingleOrDefaultAsync(row => row.RecurrenceId == authorization.RecurrenceId, ct);
        if (policy is not null) await db.Entry(policy).ReloadAsync(ct);
        if ((policy?.Version ?? 0) != draft.PolicyVersion) throw new DomainConflictException("A automação mudou. Confira nova prévia.");
        db.Add(authorization);
        var dueAt = FiscalAutomationSchedule.DueAt(authorization.FirstPeriod, authorization);
        if (policy is null) { policy = new(authorization, dueAt); db.Add(policy); }
        else policy.Activate(authorization, dueAt);
        db.AuditEvents.Add(new AuditEvent(authorization.OfficeId, actorId, clientId, "fiscal_automation.authorized",
            nameof(FiscalAutomationPolicy), policy.Id, new { authorizationId = authorization.Id, authorization.Policy,
                authorization.Day, authorization.Hour, authorization.Minute, authorization.MaximumOverdueMonths,
                authorization.Timezone, authorization.PreparationId, authorization.Reason }, clock.UtcNow));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
    public async Task PauseAsync(Guid actorId, Guid clientId, int version, CancellationToken ct)
    {
        await approvals.ReadAsync(actorId, clientId, 1, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await FiscalRecurrenceLock.AcquireAsync(db, clientId, ct);
        var view = await ReadAsync(actorId, clientId, 1, ct);
        var policyId = view.Policy?.Id ?? throw new DomainNotFoundException("Automação não encontrada.");
        var policy = await db.Set<FiscalAutomationPolicy>().SingleOrDefaultAsync(row => row.Id == policyId, ct)
            ?? throw new DomainNotFoundException("Automação não encontrada.");
        await db.Entry(policy).ReloadAsync(ct);
        if (policy.Version != version) throw new DomainConflictException("A automação mudou. Confira o estado atual.");
        var actor = await db.TeamMembers.AsNoTracking().SingleAsync(row => row.Id == actorId, ct);
        policy.Pause(actor);
        db.AuditEvents.Add(new AuditEvent(policy.OfficeId, actorId, clientId, "fiscal_automation.paused", nameof(FiscalAutomationPolicy),
            policy.Id, new { policy.Version, policy.AuthorizationId }, clock.UtcNow));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    private async Task<FiscalAutomationAuthorization> BuildAuthorizationAsync(Guid actorId, FiscalAutomationDraft draft,
        FiscalAutomationView view, CancellationToken ct)
    {
        var p = view.Preparation;
        if (!p.MatchesCurrentConfiguration || p.DecisionVersion != draft.PreparationVersion
            || p.Configuration.Recurrence!.Version != draft.RuleVersion || (view.Policy?.Version ?? 0) != draft.PolicyVersion)
            throw new DomainConflictException("Revise a preparação e o estado atual antes de autorizar a automação.");
        var actor = await db.TeamMembers.AsNoTracking().SingleAsync(row => row.Id == actorId, ct);
        return new(p.Configuration.Recurrence, p.History[0], actor, draft.Day, draft.Hour, draft.Minute,
            draft.MaximumOverdueMonths, draft.Reason, clock.UtcNow);
    }
}

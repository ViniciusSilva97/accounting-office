using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalRecurrenceService(AccountingOfficeDbContext db, IApplicationClock clock,
    FiscalRoutineService routines) : IFiscalRecurrenceService
{
    public async Task<FiscalRecurrenceView> ReadAsync(Guid actorId, Guid clientId, DateOnly? period,
        FiscalRecurrenceTemplateChoice? choice, int page, CancellationToken ct, string? filter = null)
    {
        var (actor, client) = await RequireAdminClientAsync(actorId, clientId, ct);
        if (page is < 1 or > 10000) throw new DomainValidationException("Informe uma página entre 1 e 10000.");
        var rule = await Rules(actor.OfficeId, clientId).AsNoTracking().SingleOrDefaultAsync(ct);
        var timezone = await db.Offices.Where(row => row.Id == actor.OfficeId).Select(row => row.Timezone).SingleAsync(ct);
        var today = clock.Today(timezone);
        var month = period ?? rule?.NextPeriod ?? new DateOnly(today.Year, today.Month, 1);
        var configuredFamily = rule?.TemplateRevisionId is { } anchor ? await FamilyAsync(actor.OfficeId, anchor, ct) : (Guid?)null;
        var family = choice is not null ? choice.TemplateId : configuredFamily;
        var model = await routines.PreviewStartAsync(actor.Id, clientId, month, family, filter, ct);
        var responsible = await EligibleMembers(actor.OfficeId, clientId).OrderBy(row => row.FullName).ThenBy(row => row.Id)
            .Select(row => new FiscalRoutineAssignee(row.Id, row.FullName)).ToArrayAsync(ct);
        var runs = rule is null ? [] : await db.Set<FiscalRecurrenceRun>().AsNoTracking()
            .Where(row => row.OfficeId == actor.OfficeId && row.ClientId == clientId && row.RecurrenceId == rule.Id)
            .OrderByDescending(row => row.ControlVersion).Skip((page - 1) * 20).Take(21).ToArrayAsync(ct);
        var people = runs.Take(20).SelectMany(row => new[] { row.ExecutedById, row.ResponsibleId })
            .Concat(rule is null ? [] : new[] { rule.ResponsibleId, rule.UpdatedById }).Distinct().ToArray();
        var names = await db.TeamMembers.AsNoTracking().Where(row => row.OfficeId == actor.OfficeId && people.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.FullName, ct);
        return new(client.LegalName, OfficeTimeZoneResolver.Resolve(timezone), rule, month, model,
            responsible, runs.Take(20).ToArray(), page, runs.Length > 20, names,
            rule is not null && month == rule.NextPeriod && family == configuredFamily);
    }

    public async Task<FiscalRecurrenceView> PreviewAsync(Guid actorId, Guid clientId, FiscalRecurrenceDraft draft, CancellationToken ct)
    {
        var view = await ReadAsync(actorId, clientId, draft.NextPeriod, new(draft.TemplateId), 1, ct);
        EnsureVersion(view.Recurrence, draft.ExpectedVersion);
        FiscalRecurrence.ValidateConfiguration(draft.NextPeriod, draft.ResponsibleId, view.Model.Selection.TemplateRevisionId,
            draft.Reason, view.Recurrence?.NextPeriod);
        if (view.ResponsibleOptions.All(row => row.Id != draft.ResponsibleId))
            throw new DomainValidationException("Selecione um responsável ativo com acesso de alteração ao cliente.");
        var (_, client) = await RequireAdminClientAsync(actorId, clientId, ct);
        EnsureEligibleClient(client);
        return view;
    }

    public async Task SaveAsync(Guid actorId, Guid clientId, FiscalRecurrenceDraft draft,
        FiscalRoutineModelSelection selection, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (actor, client) = await RequireAdminClientAsync(actorId, clientId, ct);
        await LockAsync(clientId, ct);
        (actor, client) = await RequireAdminClientAsync(actorId, clientId, ct);
        var rule = await LockedRuleAsync(actor.OfficeId, clientId, ct);
        EnsureVersion(rule, draft.ExpectedVersion);
        var reason = FiscalRecurrence.ValidateConfiguration(draft.NextPeriod, draft.ResponsibleId,
            selection.TemplateRevisionId, draft.Reason, rule?.NextPeriod);
        EnsureEligibleClient(client);
        if (!await EligibleMembers(actor.OfficeId, clientId).AnyAsync(row => row.Id == draft.ResponsibleId, ct))
            throw new DomainValidationException("Selecione um responsável ativo com acesso de alteração ao cliente.");
        await EnsureChoiceAsync(actor.OfficeId, draft.TemplateId, selection, ct);
        await routines.ValidateRecurrenceSelectionAsync(actor.Id, clientId, draft.NextPeriod, selection, ct);
        var before = Snapshot(rule);
        if (rule is null)
        {
            rule = new(actor, clientId, draft.NextPeriod, draft.ResponsibleId, selection.TemplateRevisionId, draft.Enabled, clock.UtcNow);
            db.Set<FiscalRecurrence>().Add(rule);
        }
        else rule.Configure(actor, draft.NextPeriod, draft.ResponsibleId, selection.TemplateRevisionId,
            draft.Enabled, reason, clock.UtcNow);
        Audit(actor, rule, "fiscal_recurrence.configured", new { before, after = Snapshot(rule), reason });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task PauseAsync(Guid actorId, Guid clientId, int expectedVersion, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (actor, _) = await RequireAdminClientAsync(actorId, clientId, ct);
        await LockAsync(clientId, ct);
        (actor, _) = await RequireAdminClientAsync(actorId, clientId, ct);
        var rule = await LockedRuleAsync(actor.OfficeId, clientId, ct)
            ?? throw new DomainNotFoundException("Configure a recorrência deste cliente.");
        EnsureVersion(rule, expectedVersion);
        if (rule.Pause(actor, clock.UtcNow))
        {
            Audit(actor, rule, "fiscal_recurrence.paused", new { rule.Version, rule.NextPeriod, rule.Mode });
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task<FiscalRecurrenceRun> ExecuteAsync(Guid actorId, Guid clientId, int expectedVersion,
        DateOnly period, FiscalRoutineModelSelection selection, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (actor, client) = await RequireAdminClientAsync(actorId, clientId, ct);
        await LockAsync(clientId, ct);
        (actor, client) = await RequireAdminClientAsync(actorId, clientId, ct);
        var rule = await LockedRuleAsync(actor.OfficeId, clientId, ct)
            ?? throw new DomainNotFoundException("Configure a recorrência deste cliente.");
        var previous = await db.Set<FiscalRecurrenceRun>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.RecurrenceId == rule.Id && row.OfficeId == actor.OfficeId && row.ClientId == clientId
            && row.ControlVersion == expectedVersion, ct);
        if (previous is not null)
        {
            if (previous.Period != period) throw new DomainConflictException("O recibo corresponde a outra competência.");
            await transaction.CommitAsync(ct);
            return previous;
        }
        EnsureVersion(rule, expectedVersion);
        if (rule.NextPeriod != period || rule.Status != FiscalRecurrenceStatus.Active)
            throw new DomainConflictException("Confira a próxima competência e ative a configuração antes de executar.");
        var family = rule.TemplateRevisionId is { } anchor ? await FamilyAsync(actor.OfficeId, anchor, ct) : (Guid?)null;
        await EnsureChoiceAsync(actor.OfficeId, family, selection, ct);
        var failure = client.Status is not ClientStatus.Active and not ClientStatus.Onboarding
            ? FiscalRecurrenceFailure.ClientUnavailable
            : !await EligibleMembers(actor.OfficeId, clientId).AnyAsync(row => row.Id == rule.ResponsibleId, ct)
                ? FiscalRecurrenceFailure.ResponsibleUnavailable : FiscalRecurrenceFailure.None;
        FiscalRoutine? routine = null;
        var created = false;
        if (failure == FiscalRecurrenceFailure.None)
        {
            try
            {
                (routine, created) = await routines.CreateRecurringAsync(actor.Id, clientId, period, selection, rule.ResponsibleId, ct);
                if (routine is null) failure = FiscalRecurrenceFailure.ResponsibleUnavailable;
            }
            catch (DomainConflictException) { failure = FiscalRecurrenceFailure.ModelChanged; }
        }
        var run = new FiscalRecurrenceRun(rule, actor, failure != FiscalRecurrenceFailure.None
            ? FiscalRecurrenceOutcome.Blocked : created ? FiscalRecurrenceOutcome.Created : FiscalRecurrenceOutcome.Existing,
            failure, routine, clock.UtcNow);
        db.Set<FiscalRecurrenceRun>().Add(run);
        rule.Complete(run, actor, run.RecordedAt);
        Audit(actor, rule, "fiscal_recurrence.executed", new { runId = run.Id, run.Period, run.ControlVersion,
            run.Outcome, run.Failure, run.RoutineId, nextPeriod = rule.NextPeriod, rule.Version, rule.Mode });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return run;
    }

    private async Task EnsureChoiceAsync(Guid officeId, Guid? family, FiscalRoutineModelSelection selection, CancellationToken ct)
    {
        if (selection.TemplateRevisionId == Guid.Empty || selection.ChecklistRevisionId == Guid.Empty
            || (selection.TemplateRevisionId.HasValue && selection.ChecklistRevisionId.HasValue))
            throw new DomainValidationException("Selecione uma única origem fiscal válida.");
        if (family is { } templateId)
        {
            if (selection.TemplateRevisionId is not { } revisionId || selection.ChecklistRevisionId.HasValue)
                throw new DomainValidationException("Confira o modelo configurado na recorrência.");
            var actual = await FamilyAsync(officeId, revisionId, ct);
            if (actual != templateId) throw new DomainValidationException("A seleção pertence a outra família de modelo.");
        }
        else
        {
            if (selection.TemplateRevisionId.HasValue) throw new DomainValidationException("A recorrência usa o padrão do escritório.");
            if (selection.ChecklistRevisionId is { } id && !await db.Set<FiscalChecklistRevision>().AsNoTracking()
                .AnyAsync(row => row.OfficeId == officeId && row.Id == id, ct))
                throw new DomainNotFoundException("Revisão padrão não encontrada neste escritório.");
        }
    }

    private async Task<Guid> FamilyAsync(Guid officeId, Guid revisionId, CancellationToken ct) =>
        await db.Set<FiscalTemplateRevision>().AsNoTracking().Where(row => row.OfficeId == officeId && row.Id == revisionId)
            .Select(row => (Guid?)row.TemplateId).SingleOrDefaultAsync(ct)
        ?? throw new DomainNotFoundException("Revisão do catálogo não encontrada neste escritório.");

    private async Task<(TeamMember Actor, Client Client)> RequireAdminClientAsync(Guid actorId, Guid clientId, CancellationToken ct)
    {
        var actor = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(row => row.Id == actorId, ct);
        if (actor is null || !actor.IsActive || actor.Role != TeamRole.Admin)
            throw new DomainAuthorizationException("Somente administradores ativos podem gerenciar a recorrência assistida.");
        var client = await db.Clients.AsNoTracking().SingleOrDefaultAsync(row => row.Id == clientId, ct)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);
        return (actor, client);
    }

    private IQueryable<TeamMember> EligibleMembers(Guid officeId, Guid clientId) => db.TeamMembers.AsNoTracking()
        .Where(row => row.OfficeId == officeId && row.IsActive && row.Role != TeamRole.Viewer
            && (row.Role == TeamRole.Admin || db.ClientAssignments.Any(link => link.ClientId == clientId
                && link.UserId == row.Id && link.RevokedAt == null)));
    private IQueryable<FiscalRecurrence> Rules(Guid officeId, Guid clientId) =>
        db.Set<FiscalRecurrence>().Where(row => row.OfficeId == officeId && row.ClientId == clientId);
    private async Task<FiscalRecurrence?> LockedRuleAsync(Guid officeId, Guid clientId, CancellationToken ct)
    {
        var rule = await Rules(officeId, clientId).SingleOrDefaultAsync(ct);
        if (rule is not null) await db.Entry(rule).ReloadAsync(ct);
        return rule;
    }
    private Task LockAsync(Guid clientId, CancellationToken ct)
    {
        var key = $"fiscal-recurrence:{clientId:D}";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
    private static void EnsureVersion(FiscalRecurrence? rule, int version)
    {
        if (version < 0 || version != (rule?.Version ?? 0))
            throw new DomainConflictException("A recorrência mudou. Reabra a página e confira uma nova prévia.");
    }
    private static void EnsureEligibleClient(Client client)
    {
        if (client.Status is not ClientStatus.Active and not ClientStatus.Onboarding)
            throw new DomainValidationException("A recorrência exige cliente ativo ou em onboarding.");
    }
    private void Audit(TeamMember actor, FiscalRecurrence rule, string action, object metadata) =>
        db.AuditEvents.Add(new AuditEvent(rule.OfficeId, actor.Id, rule.ClientId, action, nameof(FiscalRecurrence),
            rule.Id, metadata, clock.UtcNow));
    private static object? Snapshot(FiscalRecurrence? rule) => rule is null ? null : new
    { rule.Version, rule.NextPeriod, rule.ResponsibleId, rule.TemplateRevisionId, rule.Status, rule.Mode };
}

using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed partial class FiscalRoutineService(
    AccountingOfficeDbContext db,
    IClientRepository clients,
    ITeamMemberRepository members,
    IOfficeRepository offices,
    IApplicationClock clock) : IFiscalRoutineService
{
    public async Task<FiscalRoutineOverview> GetAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, write: false, ct);
        var routine = await Find(client, period).AsNoTracking().SingleOrDefaultAsync(ct);
        var documents = await db.ClientDocuments.AsNoTracking()
            .Where(document => document.OfficeId == client.OfficeId
                && document.ClientId == client.Id
                && document.Category == ClientDocumentCategory.Fiscal
                && document.Competence == period)
            .OrderBy(document => document.Title)
            .ThenBy(document => document.Id)
            .Select(document => new FiscalRoutineDocument(document.Id, document.Title))
            .ToListAsync(ct);
        var team = await members.ListByOfficeAsync(client.OfficeId, ct);
        var eligibleAssignees = team.Where(client.CanChange)
            .Select(member => new FiscalRoutineAssignee(member.Id, member.FullName))
            .ToArray();
        var assigneeName = team.FirstOrDefault(member => member.Id == routine?.AssigneeId)?.FullName;
        IReadOnlyList<FiscalPendingItem> pendingItems = routine is null ? [] : await PendingItems(routine.Id)
            .AsNoTracking().OrderBy(item => item.ResolvedAt != null).ThenBy(item => item.OpenedAt).ThenBy(item => item.Id)
            .ToListAsync(ct);
        var names = team.ToDictionary(member => member.Id, member => member.FullName);
        FiscalDelayJustification[] justifications = routine is null ? [] : await db.Set<FiscalDelayJustification>().AsNoTracking()
            .Where(item => item.RoutineId == routine.Id)
            .OrderByDescending(item => item.RecordedAt).ThenByDescending(item => item.Id).Take(5).ToArrayAsync(ct);
        var checklistRevision = routine?.ChecklistRevisionId is { } revisionId
            ? await db.Set<FiscalChecklistRevision>().AsNoTracking()
                .Where(item => item.Id == revisionId && item.OfficeId == client.OfficeId)
                .Select(item => (int?)item.Revision).SingleOrDefaultAsync(ct) : null;
        var templateOrigin = routine?.TemplateRevisionId is { } templateRevisionId
            ? await db.Set<FiscalTemplateRevision>().AsNoTracking()
                .Where(item => item.OfficeId == client.OfficeId && item.Id == templateRevisionId)
                .Select(item => new FiscalRoutineTemplateOrigin(item.TemplateId, item.Revision, item.Name,
                    item.Service, item.Profile, item.EffectiveFrom)).SingleAsync(ct) : null;
        return new FiscalRoutineOverview(routine, documents, eligibleAssignees, assigneeName, pendingItems,
            justifications.Select(item => new FiscalDelayJustificationSnapshot(item.Id, item.Reason,
                item.DueDate, names.GetValueOrDefault(item.RecordedById) ?? "Membro indisponível", item.RecordedAt)).ToArray(),
            routine?.ReviewerId is { } reviewerId ? names.GetValueOrDefault(reviewerId) : null, checklistRevision, templateOrigin)
        {
            Delivery = routine is { ExternalProcessedAt: not null }
                ? await ReadDeliveriesAsync(client, routine, names, ct)
                : null,
        };
    }

    public async Task JustifyDelayAsync(Guid actorId, Guid clientId, DateOnly period,
        Guid justificationId, string? reason, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var operationKey = FormattableString.Invariant($"fiscal-delay-justification:{justificationId:D}");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({operationKey}, 0))", ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        var existing = await db.Set<FiscalDelayJustification>().SingleOrDefaultAsync(item => item.Id == justificationId, ct);
        if (existing is not null)
        {
            if (existing.RoutineId != routine.Id || existing.RecordedById != actorId
                || existing.Reason != FiscalDelayJustification.NormalizeReason(reason))
                throw new DomainConflictException("Atualize a página para registrar uma nova justificativa.");
        }
        else
        {
            var office = await offices.GetAsync(client.OfficeId, ct)
                ?? throw new DomainNotFoundException("Escritório não encontrado.");
            var item = routine.JustifyDelay(justificationId, actorId, reason, clock.Today(office.Timezone), clock.UtcNow);
            db.Set<FiscalDelayJustification>().Add(item);
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.delay_justified", nameof(FiscalRoutine), routine.Id,
                new { period, justificationId, dueDate = item.DueDate }, item.RecordedAt));
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task StartAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        if (await StartIfMissingAsync(actorId, client, period, ct))
            await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
    }

    public async Task<FiscalRoutineGenerationPreview> PreviewGenerationAsync(Guid actorId, DateOnly? period, CancellationToken ct)
    {
        var actor = await GenerationActorAsync(actorId, ct);
        var office = await offices.GetAsync(actor.OfficeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        var today = clock.Today(office.Timezone);
        var month = period ?? new DateOnly(today.Year, today.Month, 1);
        EnsureMonthlyPeriod(month);
        var accessible = await clients.ListAccessibleAsync(actor.OfficeId, actor.Id, actor.Role == TeamRole.Admin, ct);
        var eligible = accessible.Where(client => client.CanChange(actor)
                && client.Status is ClientStatus.Onboarding or ClientStatus.Active)
            .OrderBy(client => client.LegalName).ThenBy(client => client.Id).ToArray();
        var started = (await db.Set<FiscalRoutine>().AsNoTracking()
            .Where(routine => routine.OfficeId == actor.OfficeId && routine.Period == month)
            .Select(routine => routine.ClientId).ToListAsync(ct)).ToHashSet();
        return new FiscalRoutineGenerationPreview(month, eligible.Select(client =>
            new FiscalRoutineGenerationClient(client.Id, client.LegalName, started.Contains(client.Id))).ToArray());
    }

    public async Task<FiscalRoutineGenerationResult> GenerateAsync(
        Guid actorId, DateOnly period, IReadOnlyCollection<Guid> clientIds, CancellationToken ct)
    {
        EnsureMonthlyPeriod(period);
        if (clientIds.Count is < 1 or > 100)
            throw new DomainValidationException("Selecione entre 1 e 100 clientes por operação.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GenerationActorAsync(actorId, ct);
        var created = 0;
        var selected = clientIds.Distinct().Order().ToArray();
        foreach (var clientId in selected)
        {
            await LockAsync(clientId, period, ct);
            var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
            if (client.Status is not ClientStatus.Onboarding and not ClientStatus.Active)
                throw new DomainValidationException("Selecione somente clientes ativos ou em onboarding.");
            if (await StartIfMissingAsync(actorId, client, period, ct))
                created++;
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new FiscalRoutineGenerationResult(created, selected.Length - created);
    }

    private async Task<bool> StartIfMissingAsync(Guid actorId, Client client, DateOnly period, CancellationToken ct)
    {
        if (await Find(client, period).AnyAsync(ct))
            return false;

        var office = await offices.GetAsync(client.OfficeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        var revision = await db.Set<FiscalChecklistRevision>().AsNoTracking()
            .Where(item => item.OfficeId == client.OfficeId).OrderByDescending(item => item.Revision).FirstOrDefaultAsync(ct);
        var routine = new FiscalRoutine(client.OfficeId, client.Id, period, office.GetFiscalChecklist(), revision);
        db.Set<FiscalRoutine>().Add(routine);
        db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
            "fiscal_routine.started", nameof(FiscalRoutine), routine.Id, new { period }, clock.UtcNow));
        return true;
    }

    private async Task<TeamMember> GenerationActorAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await members.GetAsync(actorId, ct)
            ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
        if (!actor.IsActive || actor.Role == TeamRole.Viewer)
            throw new DomainAuthorizationException("A geração de rotinas exige permissão de alteração.");
        return actor;
    }

    private static void EnsureMonthlyPeriod(DateOnly period)
    {
        if (period.Day != 1)
            throw new DomainValidationException("Informe uma competência mensal.");
    }

    public async Task PlanAsync(Guid actorId, Guid clientId, DateOnly period, Guid? assigneeId, DateOnly? dueDate, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");

        if (assigneeId is Guid memberId)
        {
            var assignee = await members.GetAsync(memberId, ct);
            if (assignee is null || !client.CanChange(assignee))
                throw new DomainValidationException("Selecione um responsável com acesso de alteração ao cliente.");
        }

        if (routine.Plan(assigneeId, dueDate))
        {
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.planned", nameof(FiscalRoutine), routine.Id,
                new { period, assigneeId, dueDate }, clock.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task AssignReviewerAsync(Guid actorId, Guid clientId, DateOnly period, Guid? reviewerId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");

        if (reviewerId is { } memberId)
        {
            var reviewer = await members.GetAsync(memberId, ct);
            if (reviewer is null || !client.CanChange(reviewer))
                throw new DomainValidationException("Selecione um revisor com acesso de alteração ao cliente.");
        }

        var previousReviewerId = routine.ReviewerId;
        if (routine.AssignReviewer(reviewerId))
        {
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.reviewer_assigned", nameof(FiscalRoutine), routine.Id,
                new { period, previousReviewerId, reviewerId }, clock.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task OpenPendingItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, string? title, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");

        var existing = await db.Set<FiscalPendingItem>().SingleOrDefaultAsync(item => item.Id == itemId, ct);
        if (existing is not null)
        {
            if (existing.RoutineId != routine.Id || existing.Title != FiscalPendingItem.NormalizeTitle(title))
                throw new DomainConflictException("Atualize a página para registrar uma nova pendência.");
        }
        else
        {
            var item = routine.OpenPendingItem(itemId, title, clock.UtcNow);
            db.Set<FiscalPendingItem>().Add(item);
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.pending_opened", nameof(FiscalRoutine), routine.Id, new { period, itemId }, item.OpenedAt));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task ResolvePendingItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        var item = await PendingItems(routine.Id).SingleOrDefaultAsync(item => item.Id == itemId, ct)
            ?? throw new DomainNotFoundException("Pendência não encontrada nesta competência.");

        var now = clock.UtcNow;
        if (item.Resolve(now))
        {
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.pending_resolved", nameof(FiscalRoutine), routine.Id, new { period, itemId }, now));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task CompleteAsync(Guid actorId, Guid clientId, DateOnly period, FiscalRoutineStep step, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await DependencyClientAsync(actorId, clientId, true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");

        await db.Entry(routine).ReloadAsync(ct);
        if (step == FiscalRoutineStep.ReleaseForExternalProcessing && !routine.IsComplete)
            await EnsureDependenciesReleasedAsync(routine, ct);

        var hasOpenPendingItems = step != FiscalRoutineStep.ReviewDocuments
            && await PendingItems(routine.Id).AnyAsync(item => item.ResolvedAt == null, ct);
        if (routine.Complete(step, hasOpenPendingItems, actorId))
        {
            if (step == FiscalRoutineStep.ReleaseForExternalProcessing)
                await RecordSlaReleaseAsync(routine, actorId, ct);
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.step_completed", nameof(FiscalRoutine), routine.Id,
                new { period, step = step.ToString() }, clock.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task RecordExternalProcessingAsync(Guid actorId, Guid clientId, DateOnly period, string? reference,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");

        await db.Entry(routine).ReloadAsync(ct);
        var now = clock.UtcNow;
        if (routine.RecordExternalProcessing(actorId, reference, now))
        {
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.external_processed", nameof(FiscalRoutine), routine.Id,
                new { period, reference = routine.ExternalProcessingReference }, now));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private IQueryable<FiscalPendingItem> PendingItems(Guid routineId) =>
        db.Set<FiscalPendingItem>().Where(item => item.RoutineId == routineId);

    private IQueryable<FiscalRoutine> Find(Client client, DateOnly period) =>
        db.Set<FiscalRoutine>().Where(routine =>
            routine.OfficeId == client.OfficeId && routine.ClientId == client.Id && routine.Period == period);

    private async Task<Client> AuthorizeAsync(Guid actorId, Guid clientId, bool write, CancellationToken ct)
    {
        var actor = await members.GetAsync(actorId, ct)
            ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
        var client = await clients.GetAsync(clientId, ct)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");

        if (write)
            client.EnsureCanChange(actor);
        else
            client.EnsureCanView(actor);

        return client;
    }

    private Task LockAsync(Guid clientId, DateOnly period, CancellationToken ct) =>
        FiscalRoutineLock.AcquireAsync(db, clientId, period, ct);
}



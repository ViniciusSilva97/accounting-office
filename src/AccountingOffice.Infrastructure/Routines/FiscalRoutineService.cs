using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalRoutineService(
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
        return new FiscalRoutineOverview(routine, documents, eligibleAssignees, assigneeName, pendingItems,
            justifications.Select(item => new FiscalDelayJustificationSnapshot(item.Id, item.Reason,
                item.DueDate, names.GetValueOrDefault(item.RecordedById) ?? "Membro indisponível", item.RecordedAt)).ToArray());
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
        if (!await Find(client, period).AnyAsync(ct))
        {
            var office = await offices.GetAsync(client.OfficeId, ct)
                ?? throw new DomainNotFoundException("Escritório não encontrado.");
            var routine = new FiscalRoutine(client.OfficeId, client.Id, period, office.GetFiscalChecklist());
            db.Set<FiscalRoutine>().Add(routine);
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.started", nameof(FiscalRoutine), routine.Id, new { period }, clock.UtcNow));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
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
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");

        var hasOpenPendingItems = step != FiscalRoutineStep.ReviewDocuments
            && await PendingItems(routine.Id).AnyAsync(item => item.ResolvedAt == null, ct);
        if (routine.Complete(step, hasOpenPendingItems))
        {
            db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id,
                "fiscal_routine.step_completed", nameof(FiscalRoutine), routine.Id,
                new { period, step = step.ToString() }, clock.UtcNow));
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

    private Task LockAsync(Guid clientId, DateOnly period, CancellationToken ct)
    {
        var key = FormattableString.Invariant($"fiscal-routine:{clientId:D}:{period.DayNumber}");
        return db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}

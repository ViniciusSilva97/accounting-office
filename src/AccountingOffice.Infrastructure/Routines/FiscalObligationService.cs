using System.Text.Json;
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

public sealed class FiscalObligationService(AccountingOfficeDbContext db, IApplicationClock clock) : IFiscalObligationService
{
    public async Task<FiscalObligationCalendar> CalendarAsync(Guid actorId, DateOnly? month, Guid? clientId,
        bool pendingOnly, FiscalResponsibility responsibility, int page, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        if (!Enum.IsDefined(responsibility) || page is < 1 or > 10000)
            throw new DomainValidationException("Confira os filtros e a página do calendário.");
        var office = await db.Offices.AsNoTracking().SingleAsync(x => x.Id == actor.OfficeId, ct);
        var today = clock.Today(office.Timezone);
        var selected = month ?? new DateOnly(today.Year, today.Month, 1);
        if (selected.Day != 1 || selected == DateOnly.MinValue || selected.Year > 9998)
            throw new DomainValidationException("Informe um mês válido para o vencimento.");
        string? clientName = null;
        if (clientId.HasValue) clientName = (await ClientAsync(actor, clientId.Value, false, ct)).LegalName;
        var end = selected.AddMonths(1);
        var query = from item in db.Set<FiscalObligation>().AsNoTracking()
            join client in AccessibleClients(actor) on item.ClientId equals client.Id
            where item.OfficeId == actor.OfficeId && item.DueDate >= selected && item.DueDate < end
            select new { Item = item, ClientName = client.LegalName };
        if (clientId is { } selectedClient) query = query.Where(x => x.Item.ClientId == selectedClient);
        if (pendingOnly) query = query.Where(x => x.Item.Status == FiscalObligationStatus.Pending);
        if (responsibility == FiscalResponsibility.Mine) query = query.Where(x => x.Item.AssigneeId == actor.Id);
        if (responsibility == FiscalResponsibility.Unassigned) query = query.Where(x => x.Item.AssigneeId == null);
        var rows = await query.OrderBy(x => x.Item.DueDate).ThenBy(x => x.ClientName).ThenBy(x => x.Item.Id)
            .Skip((page - 1) * 50).Take(51).ToArrayAsync(ct);
        var ids = rows.Take(50).Where(x => x.Item.AssigneeId.HasValue).Select(x => x.Item.AssigneeId!.Value).Distinct().ToArray();
        var names = await db.TeamMembers.AsNoTracking().Where(x => x.OfficeId == actor.OfficeId && ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName, ct);
        return new(selected, today, clientId, clientName, actor.Role != TeamRole.Viewer,
            rows.Take(50).Select(x => new FiscalObligationRow(x.Item.Id, x.Item.ClientId, x.ClientName, x.Item.Title,
                x.Item.Period, x.Item.DueDate, x.Item.Status, x.Item.AssigneeId is { } id ? names.GetValueOrDefault(id) : null,
                x.Item.Status == FiscalObligationStatus.Pending && x.Item.DueDate < today)).ToArray(), page, rows.Length > 50);
    }
    public async Task<FiscalObligationDetail> ReadAsync(Guid actorId, Guid clientId, Guid? id, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        var client = await ClientAsync(actor, clientId, false, ct);
        var item = id.HasValue ? await Items(actor.OfficeId, clientId).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainNotFoundException("Obrigação não encontrada neste cliente.") : null;
        var zone = OfficeTimeZoneResolver.Resolve(await db.Offices.Where(x => x.Id == actor.OfficeId).Select(x => x.Timezone).SingleAsync(ct));
        var entries = item is null ? [] : await db.AuditEvents.FromSqlInterpolated($"""
            SELECT * FROM audit_events
            WHERE "OfficeId" = {actor.OfficeId} AND "ClientId" = {clientId}
                AND "ObjectType" = 'FiscalObligation' AND "ObjectId" = {item.Id}
                AND "Action" = 'fiscal_obligation.changed'
            ORDER BY (("MetadataJson"->'After'->>'Version')::integer) DESC, "Id" DESC
            LIMIT 20
            """).AsNoTracking().ToArrayAsync(ct);
        var changes = entries.Select(x => ReadAudit(x.MetadataJson)).ToArray();
        var people = entries.Select(x => x.ActorId).Concat(changes.SelectMany(x => new[] { x?.Before?.AssigneeId, x?.After.AssigneeId })
            .Where(x => x.HasValue).Select(x => x!.Value)).Concat(item?.AssigneeId is { } assignee ? [assignee] : []).Distinct().ToArray();
        var names = await db.TeamMembers.AsNoTracking().Where(x => x.OfficeId == actor.OfficeId && people.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName, ct);
        var choices = await Eligible(actor.OfficeId, clientId).OrderBy(x => x.FullName).ThenBy(x => x.Id)
            .Select(x => new FiscalRoutineAssignee(x.Id, x.FullName)).ToListAsync(ct);
        if (item?.AssigneeId is { } unavailable && choices.All(x => x.Id != unavailable))
            choices.Add(new(unavailable, (names.GetValueOrDefault(unavailable) ?? "Membro") + " — indisponível; selecione outro"));
        return new(client.LegalName, zone, item, actor.Role != TeamRole.Viewer, choices, names,
            entries.Select((x, i) => new FiscalObligationHistory(x.OccurredAt,
                names.GetValueOrDefault(x.ActorId) ?? "Membro indisponível", changes[i])).ToArray());
    }
    public async Task SaveAsync(Guid actorId, Guid clientId, FiscalObligationDraft draft, CancellationToken ct)
    {
        if (draft.Id == Guid.Empty) throw new DomainValidationException("Abra um novo formulário para cadastrar a obrigação.");
        var actor = await ActorAsync(actorId, ct); await ClientAsync(actor, clientId, true, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(draft.Id, ct);
        actor = await ActorAsync(actorId, ct); var client = await ClientAsync(actor, clientId, true, ct);
        if (client.Status is not (ClientStatus.Active or ClientStatus.Onboarding))
            throw new DomainValidationException("Novo planejamento exige cliente ativo ou em onboarding.");
        var item = await db.Set<FiscalObligation>().SingleOrDefaultAsync(x => x.Id == draft.Id, ct);
        if (item is not null)
        {
            await db.Entry(item).ReloadAsync(ct);
            if (item.OfficeId != actor.OfficeId || item.ClientId != clientId)
                throw new DomainConflictException("Identificador indisponível. Abra um novo formulário.");
            if (draft.Version == 0 && item.Version == 1 && item.CreatedById == actorId && item.Period == draft.Period
                && item.Matches(draft.Title, draft.DueDate, draft.AssigneeId, draft.Reference))
            { await tx.CommitAsync(ct); return; }
            if (item.Version != draft.Version || item.Period != draft.Period)
                throw new DomainConflictException("A obrigação mudou ou a competência não corresponde ao registro. Reabra a página.");
        }
        else if (draft.Version != 0) throw new DomainConflictException("O registro mudou. Abra um novo formulário.");
        FiscalObligation.ValidateFields(draft.Title, draft.DueDate, draft.AssigneeId, draft.Reference);
        if (draft.AssigneeId is { } responsible && !await Eligible(actor.OfficeId, clientId).AnyAsync(x => x.Id == responsible, ct))
            throw new DomainValidationException("Selecione responsável ativo com acesso de alteração ao cliente.");
        var before = item is null ? null : Snapshot(item);
        var changed = item is null;
        if (item is null)
        {
            item = new(draft.Id, actor.OfficeId, clientId, actorId, draft.Period, draft.Title, draft.DueDate,
                draft.AssigneeId, draft.Reference, clock.UtcNow); db.Add(item);
        }
        else changed = item.Edit(actorId, draft.Title, draft.DueDate, draft.AssigneeId, draft.Reference, draft.Reason ?? "", clock.UtcNow);
        if (changed)
        {
            Audit(actorId, item, before, before is null ? "Cadastro pelo escritório" : FiscalObligation.NormalizeReason(draft.Reason));
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
    }
    public async Task TransitionAsync(Guid actorId, Guid clientId, Guid id, int version, FiscalObligationStatus status, string reason, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct); await ClientAsync(actor, clientId, true, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct); await LockAsync(id, ct);
        actor = await ActorAsync(actorId, ct); await ClientAsync(actor, clientId, true, ct);
        var item = await Items(actor.OfficeId, clientId).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainNotFoundException("Obrigação não encontrada neste cliente.");
        await db.Entry(item).ReloadAsync(ct);
        if (version != item.Version) throw new DomainConflictException("A obrigação mudou. Reabra a página antes de registrar outra ação.");
        var before = Snapshot(item);
        if (item.Transition(actorId, status, reason, clock.UtcNow))
        { Audit(actorId, item, before, FiscalObligation.NormalizeReason(reason)); await db.SaveChangesAsync(ct); }
        await tx.CommitAsync(ct);
    }
    private IQueryable<FiscalObligation> Items(Guid officeId, Guid clientId) => db.Set<FiscalObligation>().Where(x => x.OfficeId == officeId && x.ClientId == clientId);
    private async Task<TeamMember> ActorAsync(Guid id, CancellationToken ct) => await db.TeamMembers.AsNoTracking()
        .SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct) ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
    private IQueryable<Client> AccessibleClients(TeamMember actor) => db.Clients.AsNoTracking().Where(x => x.OfficeId == actor.OfficeId
        && (actor.Role == TeamRole.Admin || db.ClientAssignments.Any(a => a.ClientId == x.Id && a.UserId == actor.Id && a.RevokedAt == null)));
    private async Task<Client> ClientAsync(TeamMember actor, Guid id, bool write, CancellationToken ct)
    {
        if (write && actor.Role == TeamRole.Viewer) throw new DomainAuthorizationException("Perfil de consulta não altera obrigações.");
        return await AccessibleClients(actor).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainAuthorizationException("Cliente indisponível na carteira atual.");
    }
    private IQueryable<TeamMember> Eligible(Guid officeId, Guid clientId) => db.TeamMembers.AsNoTracking().Where(x => x.OfficeId == officeId
        && x.IsActive && x.Role != TeamRole.Viewer && (x.Role == TeamRole.Admin
            || db.ClientAssignments.Any(a => a.ClientId == clientId && a.UserId == x.Id && a.RevokedAt == null)));
    private Task LockAsync(Guid id, CancellationToken ct)
    { var key = $"fiscal-obligation:{id:D}"; return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct); }
    private static FiscalObligationSnapshot Snapshot(FiscalObligation item) => new(item.Version, item.Title, item.Period, item.DueDate, item.AssigneeId, item.Reference, item.Status);
    private void Audit(Guid actorId, FiscalObligation item, FiscalObligationSnapshot? before, string reason) =>
        db.AuditEvents.Add(new AuditEvent(item.OfficeId, actorId, item.ClientId, "fiscal_obligation.changed", nameof(FiscalObligation),
            item.Id, new FiscalObligationAudit(before, Snapshot(item), reason), clock.UtcNow));
    private static FiscalObligationAudit? ReadAudit(string json)
    { try { return JsonSerializer.Deserialize<FiscalObligationAudit>(json); } catch (JsonException) { return null; } }
}

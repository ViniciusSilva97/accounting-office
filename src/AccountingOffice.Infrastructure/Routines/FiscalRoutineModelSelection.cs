using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed partial class FiscalRoutineService
{
    public async Task<FiscalRoutineModelPreview> PreviewStartAsync(Guid actorId, Guid clientId, DateOnly period,
        Guid? templateId, string? filter, CancellationToken ct)
    {
        EnsureMonthlyPeriod(period);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        return await PreviewModelAsync(client.OfficeId, period, templateId, filter, ct);
    }

    public async Task<FiscalRoutineGenerationPreview> PreviewGenerationAsync(Guid actorId, DateOnly? period,
        Guid? templateId, string? filter, CancellationToken ct)
    {
        var preview = await PreviewGenerationAsync(actorId, period, ct);
        if (preview.Clients.Count == 0)
            return preview;
        var actor = await GenerationActorAsync(actorId, ct);
        return preview with { Model = await PreviewModelAsync(actor.OfficeId, preview.Period, templateId, filter, ct) };
    }

    public async Task StartAsync(Guid actorId, Guid clientId, DateOnly period,
        FiscalRoutineModelSelection selection, CancellationToken ct)
    {
        EnsureMonthlyPeriod(period);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        if (!await Find(client, period).AnyAsync(ct))
        {
            var source = await ConfirmModelAsync(client.OfficeId, period, selection, ct);
            AddSelectedRoutine(actorId, client, period, source);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task<FiscalRoutineGenerationResult> GenerateAsync(Guid actorId, DateOnly period,
        IReadOnlyCollection<Guid> clientIds, FiscalRoutineModelSelection selection, CancellationToken ct)
    {
        EnsureMonthlyPeriod(period);
        if (clientIds.Count is < 1 or > 100)
            throw new DomainValidationException("Selecione entre 1 e 100 clientes por operação.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var actor = await GenerationActorAsync(actorId, ct);
        var ids = clientIds.Distinct().Order().ToArray();
        // Same order and key as individual creation. Content locks come only after these locks.
        foreach (var id in ids)
            await LockAsync(id, period, ct);
        var pending = new List<Client>();
        foreach (var id in ids)
        {
            var client = await AuthorizeAsync(actorId, id, write: true, ct);
            if (client.Status is not ClientStatus.Onboarding and not ClientStatus.Active)
                throw new DomainValidationException("Selecione somente clientes ativos ou em onboarding.");
            if (!await Find(client, period).AnyAsync(ct))
                pending.Add(client);
        }
        if (pending.Count > 0)
        {
            // Validate the whole batch and resolve once, before adding any routine.
            var source = await ConfirmModelAsync(actor.OfficeId, period, selection, ct);
            foreach (var client in pending)
                AddSelectedRoutine(actorId, client, period, source);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return new(pending.Count, ids.Length - pending.Count);
    }

    private async Task<FiscalRoutineModelPreview> PreviewModelAsync(Guid officeId, DateOnly period,
        Guid? templateId, string? filter, CancellationToken ct)
    {
        var term = filter?.Trim() ?? "";
        if (term.Length > 120 || templateId == Guid.Empty)
            throw new DomainValidationException("Selecione um modelo válido e pesquise com até 120 caracteres.");
        var candidates = ApplicableTemplates(officeId, period);
        FiscalTemplateRevision? selected = null;
        if (templateId.HasValue)
            selected = await candidates.SingleOrDefaultAsync(row => row.TemplateId == templateId, ct)
                ?? throw new DomainNotFoundException("Modelo indisponível nesta competência e escritório.");
        var query = candidates;
        if (term.Length > 0)
        {
            var lower = term.ToLowerInvariant();
            query = query.Where(row => row.Name.ToLower().Contains(lower) || row.Service.ToLower().Contains(lower)
                || row.Profile.ToLower().Contains(lower));
        }
        var rows = await query.OrderBy(row => row.Name).ThenBy(row => row.TemplateId).Take(51).ToArrayAsync(ct);
        var options = rows.Take(50).ToList();
        if (selected is not null && options.All(row => row.Id != selected.Id))
            options.Add(selected);
        var standard = selected is null ? await ReadStandardAsync(officeId, ct) : null;
        return new(new(selected?.Id, standard?.Revision?.Id), selected is null ? null : Origin(selected),
            standard?.Revision?.Revision, selected?.GetChecklist() ?? standard!.Checklist,
            options.Select(row => new FiscalRoutineModelOption(row.TemplateId, row.Name, row.Service, row.Profile,
                row.Revision, row.EffectiveFrom)).ToArray(), rows.Length > 50, term);
    }

    private IQueryable<FiscalTemplateRevision> ApplicableTemplates(Guid officeId, DateOnly period) =>
        db.Set<FiscalTemplateRevision>().AsNoTracking().Where(row => row.OfficeId == officeId
            && row.EffectiveFrom <= period && !db.Set<FiscalTemplateRevision>().Any(next =>
                next.OfficeId == officeId && next.TemplateId == row.TemplateId && next.EffectiveFrom <= period
                && next.Revision > row.Revision));

    private async Task<SelectedModel> ConfirmModelAsync(Guid officeId, DateOnly period,
        FiscalRoutineModelSelection selection, CancellationToken ct)
    {
        if (selection.TemplateRevisionId == Guid.Empty || selection.ChecklistRevisionId == Guid.Empty
            || (selection.TemplateRevisionId.HasValue && selection.ChecklistRevisionId.HasValue))
            throw new DomainValidationException("Selecione uma única origem fiscal válida.");
        if (selection.TemplateRevisionId is { } id)
        {
            var requested = await db.Set<FiscalTemplateRevision>().AsNoTracking()
                .SingleOrDefaultAsync(row => row.OfficeId == officeId && row.Id == id, ct)
                ?? throw new DomainNotFoundException("Revisão fiscal não encontrada neste escritório.");
            var key = $"fiscal-template:{officeId:D}:{requested.TemplateId:D}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            if (requested.EffectiveFrom > period)
                throw new DomainValidationException("O modelo ainda não está vigente nesta competência.");
            var current = await ApplicableTemplates(officeId, period)
                .SingleAsync(row => row.TemplateId == requested.TemplateId, ct);
            if (current.Id != id)
                throw new DomainConflictException("O modelo mudou. Confira uma nova prévia antes de confirmar.");
            return new(current.GetChecklist(), null, current);
        }
        else
        {
            var key = $"fiscal-checklist:{officeId:D}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            var standard = await ReadStandardAsync(officeId, ct);
            if (standard.Revision?.Id != selection.ChecklistRevisionId)
                throw new DomainConflictException("O padrão do escritório mudou. Confira uma nova prévia.");
            return new(standard.Checklist, standard.Revision, null);
        }
    }

    private async Task<StandardModel> ReadStandardAsync(Guid officeId, CancellationToken ct)
    {
        var revision = await db.Set<FiscalChecklistRevision>().AsNoTracking()
            .Where(row => row.OfficeId == officeId).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);
        var checklist = revision?.GetChecklist();
        if (checklist is null)
        {
            var office = await db.Offices.AsNoTracking().SingleAsync(row => row.Id == officeId, ct);
            checklist = office.GetFiscalChecklist();
        }
        return new(checklist, revision);
    }

    private FiscalRoutine AddSelectedRoutine(Guid actorId, Client client, DateOnly period, SelectedModel source)
    {
        var routine = CreateSelectedRoutine(client, period, source);
        db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id, "fiscal_routine.started",
            nameof(FiscalRoutine), routine.Id,
            new { period, routine.ChecklistRevisionId, routine.TemplateRevisionId }, clock.UtcNow));
        return routine;
    }

    private FiscalRoutine CreateSelectedRoutine(Client client, DateOnly period, SelectedModel source)
    {
        var routine = new FiscalRoutine(client.OfficeId, client.Id, period, source.Checklist, source.Standard, source.Template);
        db.Set<FiscalRoutine>().Add(routine);
        return routine;
    }

    private static FiscalRoutineTemplateOrigin Origin(FiscalTemplateRevision row) =>
        new(row.TemplateId, row.Revision, row.Name, row.Service, row.Profile, row.EffectiveFrom);

    private sealed record StandardModel(FiscalChecklist Checklist, FiscalChecklistRevision? Revision);
    private sealed record SelectedModel(FiscalChecklist Checklist, FiscalChecklistRevision? Standard, FiscalTemplateRevision? Template);
}

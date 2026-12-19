using System.Globalization;
using System.Text.Json;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalRoutineHistoryQuery(
    AccountingOfficeDbContext db,
    GetClientHandler getClient,
    IOfficeRepository offices,
    ITeamMemberRepository members) : IFiscalRoutineHistoryQuery
{
    private const int HistoryLimit = 100;
    private static readonly Dictionary<string, string> ActionLabels = new(StringComparer.Ordinal)
    {
        ["fiscal_routine.started"] = "Rotina iniciada",
        ["fiscal_routine.planned"] = "Planejamento atualizado",
        ["fiscal_routine.step_completed"] = "Etapa concluída",
        ["fiscal_routine.external_processed"] = "Apuração externa registrada",
        ["fiscal_routine.delivery_recorded"] = "Entrega fiscal registrada",
        ["fiscal_routine.pending_opened"] = "Pendência registrada",
        ["fiscal_routine.pending_resolved"] = "Pendência resolvida",
        ["fiscal_routine.delay_justified"] = "Atraso justificado",
        ["fiscal_routine.evidence_recorded"] = "Evidência registrada",
        ["fiscal_routine.evidence_withdrawn"] = "Evidência retirada",

        ["fiscal_routine.dependency_added"] = "Dependência registrada",
        ["fiscal_routine.dependency_cancelled"] = "Dependência cancelada",
        ["fiscal_routine.reviewer_assigned"] = "Revisor atualizado",
    };

    public async Task<FiscalRoutineHistory> ReadAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await getClient.HandleAsync(actorId, clientId, ct);
        var office = await offices.GetAsync(client.OfficeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        var zone = OfficeTimeZoneResolver.Resolve(office.Timezone);
        var routine = await db.Set<FiscalRoutine>().AsNoTracking()
            .Where(routine => routine.OfficeId == client.OfficeId && routine.ClientId == clientId && routine.Period == period)
            .SingleOrDefaultAsync(ct);
        if (routine is null)
            return new FiscalRoutineHistory(client.LegalName, zone, []);

        var actions = ActionLabels.Keys.ToArray();
        var events = await db.AuditEvents.AsNoTracking()
            .Where(entry => entry.OfficeId == client.OfficeId && entry.ClientId == clientId
                && entry.ObjectType == nameof(FiscalRoutine) && entry.ObjectId == routine.Id
                && actions.Contains(entry.Action))
            .OrderByDescending(entry => entry.OccurredAt).ThenByDescending(entry => entry.Id)
            .Take(HistoryLimit).ToListAsync(ct);
        var team = await members.ListByOfficeAsync(client.OfficeId, ct);
        var names = team.ToDictionary(member => member.Id, member => member.FullName);

        var checklist = routine.GetChecklist();
        var justifications = await db.Set<FiscalDelayJustification>().AsNoTracking()
            .Where(item => item.RoutineId == routine.Id).ToDictionaryAsync(item => item.Id, ct);
        var evidenceRows = await (from evidence in db.Set<FiscalRoutineEvidence>().AsNoTracking()
            join version in db.Set<ClientDocumentVersion>().AsNoTracking() on evidence.VersionId equals version.Id
            join document in db.ClientDocuments.AsNoTracking() on version.DocumentId equals document.Id
            where evidence.RoutineId == routine.Id && document.OfficeId == client.OfficeId && document.ClientId == clientId
            select new { evidence.Id, document.Title, version.Number }).ToArrayAsync(ct);
        var evidenceDetails = evidenceRows.ToDictionary(item => item.Id, item => $"{item.Title} · Versão {item.Number}");
        var template = routine.TemplateRevisionId is { } templateId
            ? await db.Set<FiscalTemplateRevision>().AsNoTracking()
                .Where(item => item.OfficeId == client.OfficeId && item.Id == templateId)
                .Select(item => new { item.Name, item.Service, item.Profile, item.Revision, item.EffectiveFrom })
                .SingleAsync(ct) : null;
        var originDetail = template is null ? null : $"{template.Name} · {template.Service} · {template.Profile} · Revisão {template.Revision} · Início {template.EffectiveFrom.ToString("MM/yyyy", CultureInfo.InvariantCulture)}";
        var humanEntries = events.Select(entry =>
            new FiscalRoutineHistoryEntry(entry.OccurredAt,
                names.GetValueOrDefault(entry.ActorId) ?? "Membro indisponível",
                ActionLabels[entry.Action], entry.Action == "fiscal_routine.started" ? originDetail
                    : Describe(entry, names, checklist, justifications, evidenceDetails)));
        var automated = await (from run in db.Set<FiscalAutomationRun>().AsNoTracking()
            join authorization in db.Set<FiscalAutomationAuthorization>().AsNoTracking() on run.AuthorizationId equals authorization.Id
            where run.OfficeId == client.OfficeId && run.ClientId == clientId && run.RoutineId == routine.Id
            orderby run.RecordedAt descending, run.Id descending
            select new { run.RecordedAt, run.Outcome, authorization.AuthorizedById, authorization.ResponsibleId })
            .Take(HistoryLimit).ToArrayAsync(ct);
        var systemEntries = automated.Select(run => new FiscalRoutineHistoryEntry(run.RecordedAt, "Sistema · automação mensal",
            run.Outcome == FiscalAutomationOutcome.Created ? "Rotina iniciada pela automação" : "Rotina existente reconhecida pela automação",
            $"Autorizado por {names.GetValueOrDefault(run.AuthorizedById) ?? "Membro indisponível"} · Responsável autorizado {names.GetValueOrDefault(run.ResponsibleId) ?? "Membro indisponível"}"));
        return new FiscalRoutineHistory(client.LegalName, zone,
            humanEntries.Concat(systemEntries).OrderByDescending(entry => entry.OccurredAt).Take(HistoryLimit).ToArray());
    }

    private static string? Describe(AuditEvent entry, IReadOnlyDictionary<Guid, string> names, FiscalChecklist checklist,
        IReadOnlyDictionary<Guid, FiscalDelayJustification> justifications, IReadOnlyDictionary<Guid, string> evidenceDetails)
    {
        if (entry.Action is not ("fiscal_routine.planned" or "fiscal_routine.step_completed"
            or "fiscal_routine.delay_justified" or "fiscal_routine.reviewer_assigned"
            or "fiscal_routine.evidence_recorded" or "fiscal_routine.evidence_withdrawn"
            or "fiscal_routine.dependency_added" or "fiscal_routine.dependency_cancelled"
            or "fiscal_routine.external_processed" or "fiscal_routine.delivery_recorded"))
            return null;

        try
        {
            using var json = JsonDocument.Parse(entry.MetadataJson);
            if (entry.Action == "fiscal_routine.delivery_recorded")
                return ReadString(json.RootElement, "title");
            if (entry.Action == "fiscal_routine.external_processed")
                return ReadString(json.RootElement, "reference");
            if (entry.Action is "fiscal_routine.dependency_added" or "fiscal_routine.dependency_cancelled")
                return $"Competência anterior {ReadString(json.RootElement, "prerequisitePeriod")} · {ReadString(json.RootElement, "reason")}";
            if (entry.Action is "fiscal_routine.evidence_recorded" or "fiscal_routine.evidence_withdrawn")
                return Guid.TryParse(ReadString(json.RootElement, "evidenceId"), out var evidenceId)
                    ? evidenceDetails.GetValueOrDefault(evidenceId) : null;

            if (entry.Action == "fiscal_routine.reviewer_assigned")
                return Guid.TryParse(ReadString(json.RootElement, "reviewerId"), out var reviewerId)
                    ? names.GetValueOrDefault(reviewerId) ?? "Revisor indisponível"
                    : "Sem revisor";
            if (entry.Action == "fiscal_routine.delay_justified")
                return Guid.TryParse(ReadString(json.RootElement, "justificationId"), out var justificationId)
                    && justifications.TryGetValue(justificationId, out var justification)
                    ? $"{justification.Reason} · Prazo interno {justification.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}"
                    : null;
            if (entry.Action == "fiscal_routine.step_completed")
                return Enum.TryParse<FiscalRoutineStep>(ReadString(json.RootElement, "step"), out var step)
                    && Enum.IsDefined(step) ? checklist.TitleFor(step) : null;

            var assignee = Guid.TryParse(ReadString(json.RootElement, "assigneeId"), out var id)
                ? names.GetValueOrDefault(id) ?? "Responsável indisponível"
                : "Sem responsável";
            var due = DateOnly.TryParseExact(ReadString(json.RootElement, "dueDate"), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var dueDate)
                ? dueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                : "Sem prazo";
            return $"{assignee} · {due}";
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadString(JsonElement json, string key) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}


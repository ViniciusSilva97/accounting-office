using System.Globalization;
using System.Text.Json;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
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
        ["fiscal_routine.pending_opened"] = "Pendência registrada",
        ["fiscal_routine.pending_resolved"] = "Pendência resolvida",
        ["fiscal_routine.delay_justified"] = "Atraso justificado",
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
        return new FiscalRoutineHistory(client.LegalName, zone, events.Select(entry =>
            new FiscalRoutineHistoryEntry(entry.OccurredAt,
                names.GetValueOrDefault(entry.ActorId) ?? "Membro indisponível",
                ActionLabels[entry.Action], Describe(entry, names, checklist, justifications))).ToArray());
    }

    private static string? Describe(AuditEvent entry, IReadOnlyDictionary<Guid, string> names, FiscalChecklist checklist,
        IReadOnlyDictionary<Guid, FiscalDelayJustification> justifications)
    {
        if (entry.Action is not ("fiscal_routine.planned" or "fiscal_routine.step_completed"
            or "fiscal_routine.delay_justified" or "fiscal_routine.reviewer_assigned"))
            return null;

        try
        {
            using var json = JsonDocument.Parse(entry.MetadataJson);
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


using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed partial class FiscalRoutineService
{
    internal async Task ValidateRecurrenceSelectionAsync(Guid actorId, Guid clientId, DateOnly period,
        FiscalRoutineModelSelection selection, CancellationToken ct)
    {
        RequireRecurrenceTransaction();
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        await ConfirmModelAsync(client.OfficeId, period, selection, ct);
    }

    internal async Task<(FiscalRoutine? Routine, bool Created)> CreateRecurringAsync(Guid actorId, Guid clientId,
        DateOnly period, FiscalRoutineModelSelection selection, Guid responsibleId, CancellationToken ct)
    {
        RequireRecurrenceTransaction();
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var existing = await Find(client, period).AsNoTracking().SingleOrDefaultAsync(ct);
        if (existing is not null)
            return await ResponsibleAvailableAsync(client.OfficeId, clientId, responsibleId, ct) ? (existing, false) : (null, false);
        var source = await ConfirmModelAsync(client.OfficeId, period, selection, ct);
        if (!await ResponsibleAvailableAsync(client.OfficeId, clientId, responsibleId, ct)) return (null, false);
        var routine = AddSelectedRoutine(actorId, client, period, source);
        routine.Plan(responsibleId, null);
        db.AuditEvents.Add(new AuditEvent(client.OfficeId, actorId, client.Id, "fiscal_routine.planned",
            nameof(FiscalRoutine), routine.Id, new { period, assigneeId = responsibleId, dueDate = (DateOnly?)null }, clock.UtcNow));
        return (routine, true);
    }

    private Task<bool> ResponsibleAvailableAsync(Guid officeId, Guid clientId, Guid responsibleId, CancellationToken ct) =>
        db.TeamMembers.AsNoTracking().AnyAsync(row => row.Id == responsibleId && row.OfficeId == officeId && row.IsActive
            && row.Role != TeamRole.Viewer && (row.Role == TeamRole.Admin || db.ClientAssignments.Any(link =>
                link.ClientId == clientId && link.UserId == row.Id && link.RevokedAt == null)), ct);

    private void RequireRecurrenceTransaction()
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A recorrência exige transação compartilhada com a rotina fiscal.");
    }
}

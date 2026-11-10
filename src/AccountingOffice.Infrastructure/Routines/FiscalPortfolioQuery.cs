using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalPortfolioQuery(
    AccountingOfficeDbContext db,
    IClientRepository clients,
    ITeamMemberRepository members,
    IOfficeRepository offices,
    IApplicationClock clock) : IFiscalPortfolioQuery
{
    public async Task<FiscalPortfolioSnapshot> ReadAsync(Guid actorId, DateOnly? period, FiscalPortfolioView view, CancellationToken ct)
    {
        var actor = await members.GetAsync(actorId, ct)
            ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
        if (!actor.IsActive)
            throw new DomainAuthorizationException("O usuário está inativo.");

        var office = await offices.GetAsync(actor.OfficeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        var today = clock.Today(office.Timezone);
        var month = period ?? new DateOnly(today.Year, today.Month, 1);
        var byDeadline = view != FiscalPortfolioView.Competence;
        var openOnly = view is FiscalPortfolioView.Upcoming or FiscalPortfolioView.Overdue or FiscalPortfolioView.Today;
        var accessible = await clients.ListAccessibleAsync(actor.OfficeId, actor.Id, actor.Role == TeamRole.Admin, ct);
        if (accessible.Count == 0)
            return new FiscalPortfolioSnapshot(month, []);

        var clientIds = accessible.Select(client => client.Id).ToArray();
        var query = db.Set<FiscalRoutine>().AsNoTracking()
            .Where(routine => routine.OfficeId == actor.OfficeId
                && clientIds.Contains(routine.ClientId));
        if (view == FiscalPortfolioView.Overdue)
        {
            query = query.Where(routine => routine.DueDate < today);
        }
        else if (view == FiscalPortfolioView.Today)
        {
            query = query.Where(routine => routine.DueDate == today);
        }
        else if (byDeadline)
        {
            var start = month;
            var end = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
            if (view == FiscalPortfolioView.Upcoming)
            {
                start = today;
                end = today.AddDays(6);
            }
            query = query.Where(routine => routine.DueDate >= start && routine.DueDate <= end);
        }
        else
        {
            query = query.Where(routine => routine.Period == month);
        }
        var routines = (await query.ToListAsync(ct)).ToLookup(routine => routine.ClientId);
        var team = await members.ListByOfficeAsync(actor.OfficeId, ct);
        var names = team.ToDictionary(member => member.Id, member => member.FullName);
        var rows = new List<FiscalPortfolioRow>();

        foreach (var client in accessible)
        {
            var clientRoutines = routines[client.Id];
            foreach (var routine in byDeadline ? clientRoutines : clientRoutines.DefaultIfEmpty())
            {
                if (routine is null && client.Status is ClientStatus.Closed or ClientStatus.Suspended)
                    continue;
                if (openOnly && routine is { IsComplete: true })
                    continue;

                var status = routine switch
                {
                    null => FiscalPortfolioStatus.NotStarted,
                    { IsComplete: true } => FiscalPortfolioStatus.Completed,
                    { DueDate: { } dueDate } when dueDate < today => FiscalPortfolioStatus.Overdue,
                    _ => FiscalPortfolioStatus.InProgress,
                };
                var assignee = routine?.AssigneeId is Guid id ? names.GetValueOrDefault(id) : null;
                rows.Add(new FiscalPortfolioRow(client.Id, client.LegalName, routine?.Period ?? month, status,
                    routine?.CompletedSteps ?? 0, routine?.DueDate, assignee, routine?.AssigneeId));
            }
        }

        var ordered = byDeadline
            ? rows.OrderBy(row => row.DueDate).ThenBy(row => row.Status)
            : rows.OrderBy(row => row.Status).ThenBy(row => row.DueDate ?? DateOnly.MaxValue);
        return new FiscalPortfolioSnapshot(month, ordered
            .ThenBy(row => row.ClientName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.ClientId)
            .ThenBy(row => row.Period).ToArray());
    }
}

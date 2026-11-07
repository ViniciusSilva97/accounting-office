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
    public async Task<FiscalPortfolioSnapshot> ReadAsync(Guid actorId, DateOnly? period, CancellationToken ct)
    {
        var actor = await members.GetAsync(actorId, ct)
            ?? throw new DomainAuthorizationException("Membro do escritório indisponível.");
        if (!actor.IsActive)
            throw new DomainAuthorizationException("O usuário está inativo.");

        var office = await offices.GetAsync(actor.OfficeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        var today = clock.Today(office.Timezone);
        var month = period ?? new DateOnly(today.Year, today.Month, 1);
        var accessible = await clients.ListAccessibleAsync(actor.OfficeId, actor.Id, actor.Role == TeamRole.Admin, ct);
        if (accessible.Count == 0)
            return new FiscalPortfolioSnapshot(month, []);

        var clientIds = accessible.Select(client => client.Id).ToArray();
        var routines = await db.Set<FiscalRoutine>().AsNoTracking()
            .Where(routine => routine.OfficeId == actor.OfficeId
                && routine.Period == month && clientIds.Contains(routine.ClientId))
            .ToDictionaryAsync(routine => routine.ClientId, ct);
        var team = await members.ListByOfficeAsync(actor.OfficeId, ct);
        var names = team.ToDictionary(member => member.Id, member => member.FullName);
        var rows = new List<FiscalPortfolioRow>();

        foreach (var client in accessible)
        {
            routines.TryGetValue(client.Id, out var routine);
            if (routine is null && client.Status is ClientStatus.Closed or ClientStatus.Suspended)
                continue;

            var status = routine switch
            {
                null => FiscalPortfolioStatus.NotStarted,
                { IsComplete: true } => FiscalPortfolioStatus.Completed,
                { DueDate: { } dueDate } when dueDate < today => FiscalPortfolioStatus.Overdue,
                _ => FiscalPortfolioStatus.InProgress,
            };
            var assignee = routine?.AssigneeId is Guid id ? names.GetValueOrDefault(id) : null;
            rows.Add(new FiscalPortfolioRow(client.Id, client.LegalName, status,
                routine?.CompletedSteps ?? 0, routine?.DueDate, assignee));
        }

        return new FiscalPortfolioSnapshot(month, rows.OrderBy(row => row.Status)
            .ThenBy(row => row.DueDate ?? DateOnly.MaxValue)
            .ThenBy(row => row.ClientName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.ClientId).ToArray());
    }
}

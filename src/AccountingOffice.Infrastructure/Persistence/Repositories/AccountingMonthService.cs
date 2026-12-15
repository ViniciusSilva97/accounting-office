using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class AccountingMonthService(AccountingOfficeDbContext db, IClientRepository clients,
    ITeamMemberRepository members, IApplicationClock clock) : IAccountingMonthService
{
    public async Task<AccountingMonthOverview> ReadAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: false, ct);
        var month = await db.Set<AccountingMonth>().AsNoTracking().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.Period == period, ct);
        var reviewer = month?.ReviewedById is { } reviewerId
            ? await db.TeamMembers.AsNoTracking().Where(member => member.Id == reviewerId && member.OfficeId == client.OfficeId)
                .Select(member => member.FullName).SingleOrDefaultAsync(ct)
            : null;
        var items = month is null ? [] : await Items(month).AsNoTracking()
            .OrderBy(row => row.ResolvedAt != null).ThenByDescending(row => row.OpenedAt).ThenBy(row => row.Id).ToArrayAsync(ct);
        var documents = await db.ClientDocuments.AsNoTracking()
            .Where(document => document.OfficeId == client.OfficeId && document.ClientId == client.Id
                && document.Competence == period
                && (document.Category == ClientDocumentCategory.Accounting || document.Category == ClientDocumentCategory.Financial))
            .OrderBy(document => document.Title).ThenBy(document => document.Id)
            .Select(document => new AccountingMonthDocument(document.Id, document.Title, document.Status)).ToArrayAsync(ct);
        return new AccountingMonthOverview(month, reviewer, items, documents);
    }

    public async Task OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: true, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO accounting_months ("ClientId", "Period", "OpenedById", "OpenedAt")
            VALUES ({client.Id}, {period}, {actorId}, {clock.UtcNow})
            ON CONFLICT ("ClientId", "Period") DO NOTHING
            """, ct);
    }

    public Task SetChecklistItemAsync(Guid actorId, Guid clientId, DateOnly period, AccountingChecklist item, bool completed,
        CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, month =>
        {
            month.SetChecklistItem(item, completed);
            return Task.CompletedTask;
        }, ct);

    public Task AddItemAsync(Guid actorId, Guid clientId, DateOnly period, string? title, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async month =>
        {
            var item = AccountingMonthItem.Open(month, title, actorId, clock.UtcNow);
            if (!await Items(month).AnyAsync(row => row.ResolvedAt == null && row.Title == item.Title, ct))
                db.Set<AccountingMonthItem>().Add(item);
        }, ct);

    public Task ResolveItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async month =>
        {
            var item = await Items(month).SingleOrDefaultAsync(row => row.Id == itemId, ct)
                ?? throw new DomainNotFoundException("Pendência contábil não encontrada nesta competência.");
            if (item.ResolvedAt is null)
            {
                month.EnsureOpen();
                item.Resolve(actorId, clock.UtcNow);
            }
        }, ct);

    public Task ReviewAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async month =>
        {
            var hasOpenItems = await Items(month).AnyAsync(row => row.ResolvedAt == null, ct);
            month.Review(hasOpenItems, actorId, clock.UtcNow);
        }, ct);

    private async Task WriteAsync(Guid actorId, Guid clientId, DateOnly period, Func<AccountingMonth, Task> apply,
        CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: true, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var locked = await db.Set<AccountingMonth>().FromSqlInterpolated($"""
            SELECT * FROM accounting_months WHERE "ClientId" = {client.Id} AND "Period" = {period} FOR UPDATE
            """).ToListAsync(ct);
        var month = locked.SingleOrDefault()
            ?? throw new DomainNotFoundException("Abra a competência contábil primeiro.");
        await apply(month);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private IQueryable<AccountingMonthItem> Items(AccountingMonth month) =>
        db.Set<AccountingMonthItem>().Where(item => item.ClientId == month.ClientId && item.Period == month.Period);

    private async Task<Client> AuthorizeAsync(Guid actorId, Guid clientId, DateOnly period, bool write, CancellationToken ct)
    {
        if (period.Day != 1)
            throw new DomainValidationException("Informe uma competência mensal.");
        var actor = await members.GetAsync(actorId, ct)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, ct)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (write)
            client.EnsureCanChange(actor);
        else
            client.EnsureCanView(actor);
        return client;
    }
}

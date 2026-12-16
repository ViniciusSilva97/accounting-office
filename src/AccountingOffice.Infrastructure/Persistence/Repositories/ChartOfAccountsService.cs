using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class ChartOfAccountsService(AccountingOfficeDbContext db, IClientRepository clients,
    ITeamMemberRepository members, IApplicationClock clock) : IChartOfAccountsService
{
    private static readonly (string Code, string Name, LedgerAccountGroup Group)[] StarterAccounts =
    [
        ("1.01", "Caixa", LedgerAccountGroup.Asset),
        ("1.02", "Bancos", LedgerAccountGroup.Asset),
        ("1.03", "Clientes a receber", LedgerAccountGroup.Asset),
        ("1.04", "Estoques", LedgerAccountGroup.Asset),
        ("2.01", "Fornecedores a pagar", LedgerAccountGroup.Liability),
        ("2.02", "Tributos a recolher", LedgerAccountGroup.Liability),
        ("2.03", "Salários a pagar", LedgerAccountGroup.Liability),
        ("3.01", "Capital social", LedgerAccountGroup.Equity),
        ("4.01", "Receitas de vendas", LedgerAccountGroup.Revenue),
        ("4.02", "Receitas de serviços", LedgerAccountGroup.Revenue),
        ("5.01", "Custo das mercadorias vendidas", LedgerAccountGroup.Expense),
        ("5.02", "Despesas administrativas", LedgerAccountGroup.Expense),
    ];

    public async Task<IReadOnlyList<LedgerAccount>> ListAsync(Guid actorId, Guid clientId, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, write: false, ct);
        return await Accounts(client.Id).AsNoTracking().OrderBy(row => row.Group).ThenBy(row => row.Code).ToArrayAsync(ct);
    }

    public async Task CreateAsync(Guid actorId, Guid clientId, string? code, string? name, LedgerAccountGroup group,
        CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var account = LedgerAccount.Create(client.Id, code, name, group, actorId, clock.UtcNow);
        if (await InsertAsync(account, ct) == 1)
            return;

        var existing = await Accounts(client.Id).AsNoTracking().SingleAsync(row => row.Code == account.Code, ct);
        if (existing.Name != account.Name || existing.Group != account.Group)
            throw new DomainConflictException("Já existe uma conta com esse código neste cliente.");
    }

    public async Task<int> AddStarterAccountsAsync(Guid actorId, Guid clientId, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var now = clock.UtcNow;
        var added = 0;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var (code, name, group) in StarterAccounts)
            added += await InsertAsync(LedgerAccount.Create(client.Id, code, name, group, actorId, now), ct);
        await transaction.CommitAsync(ct);
        return added;
    }

    public async Task SetActiveAsync(Guid actorId, Guid clientId, string? code, bool active, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var normalizedCode = LedgerAccount.NormalizeCode(code);
        var updated = await Accounts(client.Id).Where(row => row.Code == normalizedCode)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.IsActive, active), ct);
        if (updated == 0)
            throw new DomainNotFoundException("Conta contábil não encontrada neste cliente.");
    }

    private Task<int> InsertAsync(LedgerAccount account, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ledger_accounts ("ClientId", "Code", "Name", "Group", "IsActive", "CreatedById", "CreatedAt")
            VALUES ({account.ClientId}, {account.Code}, {account.Name}, {(int)account.Group}, TRUE, {account.CreatedById}, {account.CreatedAt})
            ON CONFLICT ("ClientId", "Code") DO NOTHING
            """, ct);

    private IQueryable<LedgerAccount> Accounts(Guid clientId) =>
        db.Set<LedgerAccount>().Where(account => account.ClientId == clientId);

    private async Task<Client> AuthorizeAsync(Guid actorId, Guid clientId, bool write, CancellationToken ct)
    {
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

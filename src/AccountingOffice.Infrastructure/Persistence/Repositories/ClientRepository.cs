using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Clients;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class ClientRepository(AccountingOfficeDbContext dbContext) : IClientRepository
{
    public async Task AddAsync(Client client, CancellationToken cancellationToken)
    {
        await dbContext.Clients.AddAsync(client, cancellationToken);
    }

    public Task<Client?> GetAsync(Guid clientId, CancellationToken cancellationToken) =>
        dbContext.Clients
            .Include(client => client.Assignments)
            .Include(client => client.OnboardingTasks)
            .SingleOrDefaultAsync(client => client.Id == clientId, cancellationToken);

    public Task<bool> TaxIdExistsAsync(
        Guid officeId,
        EntityType entityType,
        string taxId,
        CancellationToken cancellationToken) =>
        dbContext.Clients.AnyAsync(
            client => client.OfficeId == officeId
                && client.EntityType == entityType
                && client.TaxId == taxId,
            cancellationToken);
}

using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Documents;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class ClientDocumentRepository(AccountingOfficeDbContext dbContext)
    : IClientDocumentRepository
{
    public async Task AddAsync(
        ClientDocument document,
        CancellationToken cancellationToken)
    {
        await dbContext.ClientDocuments.AddAsync(document, cancellationToken);
    }

    public void AddVersion(ClientDocumentVersion version) =>
        dbContext.Entry(version).State = EntityState.Added;

    public void AddActivity(ClientDocumentActivity activity) =>
        dbContext.Entry(activity).State = EntityState.Added;

    public Task<ClientDocument?> GetAsync(
        Guid documentId,
        CancellationToken cancellationToken) =>
        dbContext.ClientDocuments
            .Include(document => document.Versions)
            .Include(document => document.Activities)
            .SingleOrDefaultAsync(document => document.Id == documentId, cancellationToken);

    public async Task<IReadOnlyList<ClientDocument>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken) =>
        await dbContext.ClientDocuments.AsNoTracking()
            .Include(document => document.Versions)
            .Include(document => document.Activities)
            .Where(document => document.ClientId == clientId)
            .OrderByDescending(document => document.UpdatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ClientDocument>> ListByClientIdsAsync(
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken) =>
        await dbContext.ClientDocuments.AsNoTracking()
            .Where(document => clientIds.Contains(document.ClientId))
            .OrderByDescending(document => document.UpdatedAt)
            .ToListAsync(cancellationToken);
}


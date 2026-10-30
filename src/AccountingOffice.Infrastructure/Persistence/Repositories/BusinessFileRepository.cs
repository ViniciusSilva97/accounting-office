using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.BusinessFiles;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class BusinessFileRepository(AccountingOfficeDbContext dbContext)
    : IBusinessFileRepository
{
    public async Task AddAsync(
        BusinessFile file,
        CancellationToken cancellationToken)
    {
        await dbContext.BusinessFiles.AddAsync(file, cancellationToken);
    }

    public void AddAnalysis(BusinessFileAnalysis analysis) =>
        dbContext.Entry(analysis).State = EntityState.Added;

    public void AddFinding(BusinessFileFinding finding) =>
        dbContext.Entry(finding).State = EntityState.Added;

    public void AddArtifact(BusinessFileArtifact artifact) =>
        dbContext.Entry(artifact).State = EntityState.Added;

    public void AddReference(BusinessFileReference reference) =>
        dbContext.Entry(reference).State = EntityState.Added;

    public Task<BusinessFile?> GetAsync(
        Guid fileId,
        CancellationToken cancellationToken) =>
        Query()
            .SingleOrDefaultAsync(file => file.Id == fileId, cancellationToken);

    public Task<BusinessFile?> GetByHashAsync(
        Guid officeId,
        Guid clientId,
        string sha256,
        CancellationToken cancellationToken) =>
        Query()
            .SingleOrDefaultAsync(
                file => file.OfficeId == officeId
                    && file.ClientId == clientId
                    && file.Sha256 == sha256,
                cancellationToken);

    public async Task<IReadOnlyList<BusinessFile>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken) =>
        await Query()
            .AsNoTracking()
            .Where(file => file.ClientId == clientId)
            .OrderByDescending(file => file.UpdatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BusinessFile>> ListByClientIdsAsync(
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken) =>
        await Query()
            .AsNoTracking()
            .Where(file => clientIds.Contains(file.ClientId))
            .OrderByDescending(file => file.UpdatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListQueuedIdsAsync(
        int limit,
        CancellationToken cancellationToken) =>
        await dbContext.BusinessFiles
            .AsNoTracking()
            .Where(file => file.Status == BusinessFileStatus.Queued)
            .OrderBy(file => file.CreatedAt)
            .Select(file => file.Id)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

    private IQueryable<BusinessFile> Query() =>
        dbContext.BusinessFiles
            .Include(file => file.Analyses)
                .ThenInclude(analysis => analysis.Findings)
            .Include(file => file.Artifacts)
            .Include(file => file.References);
}


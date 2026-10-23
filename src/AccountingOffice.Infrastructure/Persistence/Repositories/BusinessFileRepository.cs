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

    public async Task<BusinessFileSearchResult> SearchByClientAsync(
        Guid clientId,
        BusinessFileSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        var query = dbContext.BusinessFiles
            .AsNoTracking()
            .Where(file => file.ClientId == clientId);

        if (criteria.Status is not null)
        {
            query = query.Where(file => file.Status == criteria.Status);
        }

        if (criteria.SentFrom is not null)
        {
            query = query.Where(file => file.CreatedAt >= criteria.SentFrom);
        }

        if (criteria.SentUntil is not null)
        {
            query = query.Where(file => file.CreatedAt < criteria.SentUntil);
        }

        if (criteria.DetectedFormat is not null)
        {
            var format = EscapeLike(criteria.DetectedFormat);
            query = query.Where(file => file.DetectedFormat != null
                && EF.Functions.ILike(file.DetectedFormat, format, "\\"));
        }

        if (criteria.Term is not null)
        {
            var normalizedTerm = criteria.Term.ToLowerInvariant();
            var pattern = $"%{EscapeLike(criteria.Term)}%";
            query = query.Where(file =>
                EF.Functions.ILike(file.OriginalFileName, pattern, "\\")
                || (file.DetectedFormat != null
                    && EF.Functions.ILike(file.DetectedFormat, pattern, "\\"))
                || (file.DetectedLayoutVersion != null
                    && EF.Functions.ILike(file.DetectedLayoutVersion, pattern, "\\"))
                || file.Sha256.StartsWith(normalizedTerm));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(file => file.UpdatedAt)
            .ThenByDescending(file => file.Id)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Include(file => file.Analyses)
                .ThenInclude(analysis => analysis.Findings)
            .Include(file => file.Artifacts)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return new BusinessFileSearchResult(items, totalCount);
    }

    private static string EscapeLike(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private IQueryable<BusinessFile> Query() =>
        dbContext.BusinessFiles
            .Include(file => file.Analyses)
                .ThenInclude(analysis => analysis.Findings)
            .Include(file => file.Artifacts);
}


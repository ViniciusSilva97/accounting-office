using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class ServiceRequestRepository(AccountingOfficeDbContext dbContext)
    : IServiceRequestRepository
{
    public async Task AddAsync(
        ServiceRequest request,
        CancellationToken cancellationToken)
    {
        await dbContext.ServiceRequests.AddAsync(request, cancellationToken);
    }

    public void AddActivity(ServiceRequestActivity activity) =>
        dbContext.Entry(activity).State = EntityState.Added;

    public void AddDocumentLink(ServiceRequestDocumentLink link) =>
        dbContext.Entry(link).State = EntityState.Added;

    public Task<ServiceRequest?> GetAsync(
        Guid requestId,
        CancellationToken cancellationToken) =>
        dbContext.ServiceRequests
            .Include(request => request.Activities)
            .Include(request => request.DocumentLinks)
            .AsSplitQuery()
            .SingleOrDefaultAsync(request => request.Id == requestId, cancellationToken);

    public async Task<IReadOnlyList<ServiceRequest>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken) =>
        await dbContext.ServiceRequests.AsNoTracking()
            .Include(request => request.Activities)
            .Include(request => request.DocumentLinks)
            .AsSplitQuery()
            .Where(request => request.ClientId == clientId)
            .OrderByDescending(request => request.UpdatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceRequest>> ListByClientIdsAsync(
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken) =>
        await dbContext.ServiceRequests.AsNoTracking()
            .Where(request => clientIds.Contains(request.ClientId))
            .OrderByDescending(request => request.UpdatedAt)
            .ToListAsync(cancellationToken);
}


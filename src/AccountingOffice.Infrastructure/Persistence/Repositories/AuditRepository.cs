using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class AuditRepository(AccountingOfficeDbContext dbContext) : IAuditRepository
{
    public async Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        await dbContext.AuditEvents.AddAsync(auditEvent, cancellationToken);
    }

    public async Task<IReadOnlyList<AuditEvent>> ListByClientAsync(
        Guid officeId,
        Guid clientId,
        CancellationToken cancellationToken) =>
        await dbContext.AuditEvents.AsNoTracking()
            .Where(item => item.OfficeId == officeId && item.ClientId == clientId)
            .OrderByDescending(item => item.OccurredAt)
            .ToListAsync(cancellationToken);
}


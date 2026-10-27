using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Audit;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class SecurityAuditRepository(AccountingOfficeDbContext dbContext)
    : ISecurityAuditRepository
{
    public async Task AddAsync(
        SecurityAuditEvent auditEvent,
        CancellationToken cancellationToken) =>
        await dbContext.SecurityAuditEvents.AddAsync(auditEvent, cancellationToken);
}


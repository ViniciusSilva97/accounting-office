using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class OfficeRepository(AccountingOfficeDbContext dbContext) : IOfficeRepository
{
    public async Task AddAsync(Office office, CancellationToken cancellationToken)
    {
        await dbContext.Offices.AddAsync(office, cancellationToken);
    }

    public Task<Office?> GetAsync(Guid officeId, CancellationToken cancellationToken) =>
        dbContext.Offices.SingleOrDefaultAsync(
            office => office.Id == officeId,
            cancellationToken);
}


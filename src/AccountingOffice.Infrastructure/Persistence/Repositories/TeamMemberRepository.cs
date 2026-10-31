using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class TeamMemberRepository(AccountingOfficeDbContext dbContext)
    : ITeamMemberRepository
{
    public Task<TeamMember?> GetAsync(Guid memberId, CancellationToken cancellationToken) =>
        dbContext.TeamMembers.SingleOrDefaultAsync(
            member => member.Id == memberId,
            cancellationToken);

    public async Task<IReadOnlyList<TeamMember>> ListByOfficeAsync(
        Guid officeId,
        CancellationToken cancellationToken) =>
        await dbContext.TeamMembers.AsNoTracking()
            .Where(member => member.OfficeId == officeId)
            .OrderBy(member => member.FullName)
            .ToListAsync(cancellationToken);

    public Task<bool> AnyAsync(CancellationToken cancellationToken) =>
        dbContext.TeamMembers.AnyAsync(cancellationToken);

    public async Task AddAsync(TeamMember member, CancellationToken cancellationToken)
    {
        await dbContext.TeamMembers.AddAsync(member, cancellationToken);
    }
}


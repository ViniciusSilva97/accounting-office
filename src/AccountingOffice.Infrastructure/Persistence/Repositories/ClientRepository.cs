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

    public async Task AddContactAsync(
        ClientContact contact,
        CancellationToken cancellationToken)
    {
        await dbContext.ClientContacts.AddAsync(contact, cancellationToken);
    }

    public async Task AddPortalInvitationAsync(
        ClientPortalInvitation invitation,
        CancellationToken cancellationToken)
    {
        await dbContext.ClientPortalInvitations.AddAsync(invitation, cancellationToken);
    }

    public Task<Client?> GetAsync(Guid clientId, CancellationToken cancellationToken) =>
        dbContext.Clients
            .Include(client => client.Assignments)
            .Include(client => client.OnboardingTasks)
            .Include(client => client.Contacts)
            .Include(client => client.PortalInvitations)
            .SingleOrDefaultAsync(client => client.Id == clientId, cancellationToken);

    public Task<ClientPortalInvitation?> GetPortalInvitationByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken) =>
        dbContext.ClientPortalInvitations.SingleOrDefaultAsync(
            invitation => invitation.TokenHash == tokenHash,
            cancellationToken);

    public async Task<IReadOnlyList<Client>> ListAccessibleAsync(
        Guid officeId,
        Guid userId,
        bool canAccessEntireOffice,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Clients.AsNoTracking()
            .Include(client => client.Assignments)
            .Include(client => client.OnboardingTasks)
            .Include(client => client.Contacts)
            .Where(client => client.OfficeId == officeId);

        if (!canAccessEntireOffice)
        {
            query = query.Where(
                client => client.Assignments.Any(
                    assignment => assignment.UserId == userId
                        && assignment.RevokedAt == null));
        }

        return await query.OrderBy(client => client.TradeName)
            .ThenBy(client => client.LegalName)
            .ToListAsync(cancellationToken);
    }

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


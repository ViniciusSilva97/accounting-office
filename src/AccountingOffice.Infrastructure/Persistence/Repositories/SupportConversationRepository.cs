using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Support;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

public sealed class SupportConversationRepository(AccountingOfficeDbContext dbContext)
    : ISupportConversationRepository
{
    public async Task AddAsync(
        SupportConversation conversation,
        CancellationToken cancellationToken) =>
        await dbContext.SupportConversations.AddAsync(conversation, cancellationToken);

    public void AddEntry(SupportConversationEntry entry) =>
        dbContext.Entry(entry).State = EntityState.Added;

    public Task<SupportConversation?> GetAsync(
        Guid conversationId,
        CancellationToken cancellationToken) =>
        dbContext.SupportConversations
            .Include(conversation => conversation.Entries)
            .SingleOrDefaultAsync(
                conversation => conversation.Id == conversationId,
                cancellationToken);

    public async Task<IReadOnlyList<SupportConversation>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken) =>
        await dbContext.SupportConversations.AsNoTracking()
            .Include(conversation => conversation.Entries)
            .Where(conversation => conversation.ClientId == clientId)
            .OrderByDescending(conversation => conversation.UpdatedAt)
            .ToListAsync(cancellationToken);
}

using AccountingOffice.Application.Support;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Portal;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Support;

public sealed class PortalMessageReadStore(AccountingOfficeDbContext db,
    IClientRepository clients, GetPortalClientHandler portalClient, IApplicationClock clock) : IPortalMessageReadService
{
    public const int MaximumBatchSize = MessageReadLimits.MaximumBatchSize;

    public async Task<IReadOnlyList<Guid>> GetUnreadAsync(PortalMessageReadActor actor, CancellationToken ct)
    {
        var user = await AuthorizeAsync(actor, ct);
        return await Incoming(user).Where(entry => !db.Set<PortalMessageRead>()
            .Any(read => read.UserId == user.UserId && read.EntryId == entry.Id))
            .OrderBy(entry => entry.Id).Select(entry => entry.Id).ToArrayAsync(ct);
    }

    public async Task MarkReadAsync(PortalMessageReadActor actor, Guid conversationId, Guid[]? entryIds, CancellationToken ct)
    {
        var user = await AuthorizeAsync(actor, ct);
        if (entryIds is null || entryIds.Length == 0 || entryIds.Length > MaximumBatchSize)
            throw new DomainValidationException("Selecione até 200 mensagens exibidas na conversa.");
        var ids = entryIds.Distinct().ToArray();
        // Accept only explicit incoming entries from this authorized conversation. Never use a
        // wall-clock watermark: a message arriving while the form is in flight must stay unread.
        var allowed = await Incoming(user).Where(entry => entry.ConversationId == conversationId && ids.Contains(entry.Id))
            .Select(entry => entry.Id).ToArrayAsync(ct);
        if (allowed.Length != ids.Length)
            throw new DomainAuthorizationException("As mensagens não pertencem a este atendimento autorizado.");
        var now = clock.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var id in allowed)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO portal_message_reads ("UserId", "EntryId", "ReadAt")
                VALUES ({user.UserId}, {id}, {now}) ON CONFLICT ("UserId", "EntryId") DO NOTHING
                """, ct);
        await transaction.CommitAsync(ct);
    }

    private IQueryable<SupportConversationEntry> Incoming(PortalMessageReadActor user) =>
        from entry in db.SupportConversationEntries.AsNoTracking()
        join conversation in db.SupportConversations.AsNoTracking() on entry.ConversationId equals conversation.Id
        where conversation.ClientId == user.ClientId && conversation.OfficeId == user.OfficeId
            && entry.ActorKind == SupportActorKind.OfficeMember && entry.Type == SupportConversationEntryType.MessageAdded
        select entry;

    private async Task<PortalMessageReadActor> AuthorizeAsync(PortalMessageReadActor actor, CancellationToken ct)
    {
        var user = actor;
        if (!await db.Users.AnyAsync(account => account.Id == actor.UserId && account.OfficeId == actor.OfficeId
            && account.ClientId == actor.ClientId && account.ClientContactId == actor.ClientContactId
            && account.UserKind == ApplicationUserKind.ClientContact && account.PortalAccessEnabled, ct))
            throw new DomainAuthorizationException("Acesso indisponível.");
        var client = await clients.GetAsync(user.ClientId, ct);
        if (client?.OfficeId != user.OfficeId) throw new DomainAuthorizationException("Acesso indisponível.");
        await portalClient.HandleAsync(user.ClientId, user.ClientContactId, ct);
        return user;
    }
}

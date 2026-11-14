using AccountingOffice.Application.Support;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Support;

public sealed class OfficeMessageReadStore(AccountingOfficeDbContext db,
    IClientRepository clients, ITeamMemberRepository members, IApplicationClock clock) : IOfficeMessageReadService
{
    public const int MaximumBatchSize = MessageReadLimits.MaximumBatchSize;
    public const int SummaryLimit = 5;

    public async Task<OfficeUnreadMessageSummary> GetSummaryAsync(OfficeMessageReadActor actor, CancellationToken ct)
    {
        var (user, clientIds) = await AuthorizeAsync(actor, ct);
        var unread = Unread(user, clientIds);
        var total = await unread.CountAsync(ct);
        var conversations = await (
            from entry in unread
            join conversation in db.SupportConversations.AsNoTracking() on entry.ConversationId equals conversation.Id
            join client in db.Clients.AsNoTracking() on conversation.ClientId equals client.Id
            group entry by new { conversation.Id, conversation.ClientId, client.LegalName, conversation.Subject } into thread
            select new
            {
                ConversationId = thread.Key.Id,
                thread.Key.ClientId,
                ClientName = thread.Key.LegalName,
                thread.Key.Subject,
                Unread = thread.Count(),
                LatestMessageAt = thread.Max(entry => entry.OccurredAt),
            })
            .OrderByDescending(thread => thread.LatestMessageAt).ThenBy(thread => thread.ConversationId)
            .Take(SummaryLimit)
            .Select(thread => new OfficeUnreadConversation(thread.ConversationId, thread.ClientId,
                thread.ClientName, thread.Subject, thread.Unread, thread.LatestMessageAt)).ToArrayAsync(ct);
        return new OfficeUnreadMessageSummary(total, conversations);
    }

    public async Task<IReadOnlyList<Guid>> GetUnreadAsync(OfficeMessageReadActor actor, Guid clientId, CancellationToken ct)
    {
        var user = await AuthorizeClientAsync(actor, clientId, ct);
        return await Unread(user, [clientId]).OrderBy(entry => entry.Id).Select(entry => entry.Id).ToArrayAsync(ct);
    }

    public async Task MarkReadAsync(OfficeMessageReadActor actor, Guid clientId, Guid conversationId,
        Guid[]? entryIds, CancellationToken ct)
    {
        var user = await AuthorizeClientAsync(actor, clientId, ct);
        if (entryIds is null || entryIds.Length == 0 || entryIds.Length > MaximumBatchSize)
            throw new DomainValidationException("Selecione até 200 mensagens exibidas na conversa.");
        var ids = entryIds.Distinct().ToArray();
        var allowed = await Incoming(user, [clientId])
            .Where(entry => entry.ConversationId == conversationId && ids.Contains(entry.Id))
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

    // O registro existente é identificado por usuário Identity e mensagem, incluindo contas da equipe.
    private IQueryable<SupportConversationEntry> Unread(OfficeMessageReadActor user, Guid[] clientIds) =>
        Incoming(user, clientIds).Where(entry => !db.Set<PortalMessageRead>()
            .Any(read => read.UserId == user.UserId && read.EntryId == entry.Id));

    private IQueryable<SupportConversationEntry> Incoming(OfficeMessageReadActor user, Guid[] clientIds) =>
        from entry in db.SupportConversationEntries.AsNoTracking()
        join conversation in db.SupportConversations.AsNoTracking() on entry.ConversationId equals conversation.Id
        where conversation.OfficeId == user.OfficeId && clientIds.Contains(conversation.ClientId)
            && entry.ActorKind == SupportActorKind.ClientContact
            && (entry.Type == SupportConversationEntryType.Opened || entry.Type == SupportConversationEntryType.MessageAdded)
        select entry;

    private async Task<OfficeMessageReadActor> AuthorizeClientAsync(OfficeMessageReadActor actor, Guid clientId, CancellationToken ct)
    {
        var (user, clientIds) = await AuthorizeAsync(actor, ct);
        if (!clientIds.Contains(clientId))
            throw new DomainAuthorizationException("Você não pode consultar este atendimento.");
        return user;
    }

    private async Task<(OfficeMessageReadActor User, Guid[] ClientIds)> AuthorizeAsync(OfficeMessageReadActor actor, CancellationToken ct)
    {
        var user = actor;
        if (!await db.Users.AnyAsync(account => account.Id == actor.UserId && account.OfficeId == actor.OfficeId
            && account.TeamMemberId == actor.TeamMemberId && account.Role == actor.Role
            && account.UserKind == ApplicationUserKind.OfficeMember, ct))
            throw new DomainAuthorizationException("Acesso indisponível.");
        var member = await members.GetAsync(user.TeamMemberId, ct);
        if (member is null || !member.IsActive || member.OfficeId != user.OfficeId || member.Role != user.Role)
            throw new DomainAuthorizationException("Acesso indisponível.");
        var accessible = await clients.ListAccessibleAsync(member.OfficeId, member.Id, member.Role == TeamRole.Admin, ct);
        return (user, accessible.Select(client => client.Id).ToArray());
    }
}

using System.Security.Claims;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Portal;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Api.Realtime;

public sealed class PortalMessageReadService(AccountingOfficeDbContext db,
    SignInManager<ApplicationUser> signIn, IClientRepository clients, GetPortalClientHandler portalClient)
{
    public const int MaximumBatchSize = 200;

    public async Task<IReadOnlyList<Guid>> GetUnreadAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var user = await AuthorizeAsync(principal, ct);
        return await Incoming(user).Where(entry => !db.Set<PortalMessageRead>()
            .Any(read => read.UserId == user.Id && read.EntryId == entry.Id))
            .OrderBy(entry => entry.Id).Select(entry => entry.Id).ToArrayAsync(ct);
    }

    public async Task MarkReadAsync(ClaimsPrincipal principal, Guid conversationId, Guid[]? entryIds, CancellationToken ct)
    {
        var user = await AuthorizeAsync(principal, ct);
        if (entryIds is null || entryIds.Length == 0 || entryIds.Length > MaximumBatchSize)
            throw new DomainValidationException("Selecione até 200 mensagens exibidas na conversa.");
        var ids = entryIds.Distinct().ToArray();
        // Accept only explicit incoming entries from this authorized conversation. Never use a
        // wall-clock watermark: a message arriving while the form is in flight must stay unread.
        var allowed = await Incoming(user).Where(entry => entry.ConversationId == conversationId && ids.Contains(entry.Id))
            .Select(entry => entry.Id).ToArrayAsync(ct);
        if (allowed.Length != ids.Length)
            throw new DomainAuthorizationException("As mensagens não pertencem a este atendimento autorizado.");
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var id in allowed)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO portal_message_reads ("UserId", "EntryId", "ReadAt")
                VALUES ({user.Id}, {id}, {now}) ON CONFLICT ("UserId", "EntryId") DO NOTHING
                """, ct);
        await transaction.CommitAsync(ct);
    }

    private IQueryable<SupportConversationEntry> Incoming(ApplicationUser user) =>
        from entry in db.SupportConversationEntries.AsNoTracking()
        join conversation in db.SupportConversations.AsNoTracking() on entry.ConversationId equals conversation.Id
        where conversation.ClientId == user.ClientId && conversation.OfficeId == user.OfficeId
            && entry.ActorKind == SupportActorKind.OfficeMember && entry.Type == SupportConversationEntryType.MessageAdded
        select entry;

    private async Task<ApplicationUser> AuthorizeAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        var user = await signIn.ValidateSecurityStampAsync(principal)
            ?? throw new DomainAuthorizationException("Sessão encerrada.");
        if (user.UserKind != ApplicationUserKind.ClientContact || !user.PortalAccessEnabled
            || !principal.HasClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
            || user.ClientId != CurrentUser.ClientId(principal)
            || user.ClientContactId != CurrentUser.ClientContactId(principal))
            throw new DomainAuthorizationException("Acesso indisponível.");
        var client = await clients.GetAsync(user.ClientId!.Value, ct);
        if (client?.OfficeId != user.OfficeId) throw new DomainAuthorizationException("Acesso indisponível.");
        await portalClient.HandleAsync(user.ClientId.Value, user.ClientContactId!.Value, ct);
        return user;
    }
}

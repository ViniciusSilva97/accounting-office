using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Portal;
using AccountingOffice.Application.Support;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Api.Realtime;

public sealed record LiveState(string Revision, int Unread, DateTimeOffset? AlertAt, string Home, int UnreadMessages = 0);

public sealed class LiveStateReader(
    SignInManager<ApplicationUser> signIn,
    ITeamMemberRepository members,
    IClientRepository clients,
    GetOperationsDashboardHandler officeDashboard,
    GetPortalDashboardHandler portalDashboard,
    GetPortalClientHandler portalClient,
    ListClientSupportConversationsHandler officeSupport,
    ListPortalSupportConversationsHandler portalSupport,
    PortalMessageReadService messageReads,
    OfficeMessageReadService officeMessageReads,
    PortalConversationAccess conversationAccess)
{
    public async Task<LiveState> ReadAsync(ClaimsPrincipal principal, Guid? requestedClient,
        CancellationToken cancellationToken)
    {
        var user = await signIn.ValidateSecurityStampAsync(principal)
            ?? throw new DomainAuthorizationException("Sessão encerrada.");
        if (user.UserKind == ApplicationUserKind.ClientContact)
        {
            if (!user.PortalAccessEnabled || !principal.HasClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
                || user.ClientId != CurrentUser.ClientId(principal)
                || user.ClientContactId != CurrentUser.ClientContactId(principal)
                || (requestedClient.HasValue && requestedClient != user.ClientId))
                throw new DomainAuthorizationException("Acesso indisponível.");
            var clientId = user.ClientId!.Value;
            var contactId = user.ClientContactId!.Value;
            var client = await clients.GetAsync(clientId, cancellationToken);
            if (client?.OfficeId != user.OfficeId) throw new DomainAuthorizationException("Acesso indisponível.");
            await portalClient.HandleAsync(clientId, contactId, cancellationToken);
            var dashboard = await portalDashboard.HandleAsync(clientId, contactId, cancellationToken);
            var conversationsEnabled = await conversationAccess.IsEnabledAsync(principal, cancellationToken);
            IReadOnlyList<SupportConversationSnapshot> conversations = conversationsEnabled
                ? await portalSupport.HandleAsync(clientId, contactId, cancellationToken)
                : [];
            var alertAt = conversations.SelectMany(c => c.Entries)
                .Where(e => e.ActorKind == SupportActorKind.OfficeMember)
                .Select(e => (DateTimeOffset?)e.OccurredAt).Max();
            IReadOnlyList<Guid> unreadMessages = conversationsEnabled
                ? await messageReads.GetUnreadAsync(principal, cancellationToken)
                : [];
            var revision = Hash(new { dashboard, conversationsEnabled, conversations, unreadMessages });
            return new(revision, dashboard.WaitingClientRequests +
                conversations.Count(c => c.Status == SupportConversationStatus.WaitingClient), alertAt, "/portal", unreadMessages.Count);
        }
        if (user.TeamMemberId != CurrentUser.TeamMemberId(principal))
            throw new DomainAuthorizationException("Sessão encerrada.");
        var member = await members.GetAsync(user.TeamMemberId!.Value, cancellationToken);
        if (member is null || !member.IsActive || member.OfficeId != user.OfficeId || member.Role != user.Role)
            throw new DomainAuthorizationException("Acesso indisponível.");
        var office = await officeDashboard.HandleAsync(member.Id, cancellationToken);
        IReadOnlyList<SupportConversationSnapshot> support = [];
        IReadOnlyList<Guid> unreadOfficeMessages = [];
        if (requestedClient is Guid selected)
        {
            support = await officeSupport.HandleAsync(member.Id, selected, cancellationToken);
            unreadOfficeMessages = await officeMessageReads.GetUnreadAsync(principal, selected, cancellationToken);
        }
        return new(Hash(new { office, support, unreadOfficeMessages }), office.UnreadNotifications,
            office.Notifications.Where(n => n.ReadAt is null).Select(n => (DateTimeOffset?)n.CreatedAt).Max(), "/dashboard");
    }

    private static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
}


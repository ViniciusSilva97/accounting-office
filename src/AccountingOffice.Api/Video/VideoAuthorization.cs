using System.Security.Claims;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Identity;

namespace AccountingOffice.Api.Video;

public sealed record VideoParticipant(Guid UserId, bool IsPortal, AppointmentRoomContext Room, Guid ActorId, string Name);

public sealed class VideoAuthorization(MessageReadSession sessions, IAppointmentRoomAccess rooms,
    IClientRepository clients, ITeamMemberRepository members)
{
    public async Task<VideoParticipant> RequireAsync(ClaimsPrincipal principal, Guid appointmentId, CancellationToken ct)
    {
        var external = principal.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString());
        Guid userId, officeId, actorId;
        string name = "";
        AppointmentRoomContext room;
        if (external)
        {
            var actor = await sessions.PortalAsync(principal);
            userId = actor.UserId; officeId = actor.OfficeId; actorId = actor.ClientContactId;
            room = await rooms.RequirePortalAsync(actor.ClientId, actor.ClientContactId, appointmentId, ct);
        }
        else
        {
            var actor = await sessions.OfficeAsync(principal);
            var member = await members.GetAsync(actor.TeamMemberId, ct);
            if (member is null || member.OfficeId != actor.OfficeId || member.Role != actor.Role)
                throw new DomainAuthorizationException("Sessão indisponível para a chamada.");
            userId = actor.UserId; officeId = actor.OfficeId; actorId = actor.TeamMemberId; name = member.FullName;
            room = await rooms.RequireOfficeAsync(actor.TeamMemberId, appointmentId, ct);
        }
        if (!room.CanUseVideo)
            throw new DomainValidationException("O vídeo ainda está limitado ao solicitante e ao responsável. Use o chat e os documentos como convidado.");
        var client = await clients.GetAsync(room.ClientId, ct);
        if (client?.OfficeId != officeId) throw new DomainAuthorizationException("A chamada não pertence ao seu escritório.");
        if (external) name = client!.Contacts.FirstOrDefault(contact => contact.Id == actorId && contact.IsActive)?.FullName
            ?? throw new DomainAuthorizationException("Contato indisponível.");
        return new(userId, external, room, actorId, name);
    }
}

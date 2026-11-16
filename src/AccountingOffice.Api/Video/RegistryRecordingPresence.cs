using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Api.Video;

public sealed class RegistryRecordingPresence(VideoRoomRegistry registry, VideoAuthorization authorization) : IRecordingPresence
{
    public async Task<RecordingPresence> ReadAsync(Guid appointmentId, bool requireLiveAuthorization, CancellationToken ct)
    {
        var version = registry.RecordingVersion(appointmentId);
        var peers = registry.Snapshot().Where(p => p.AppointmentId == appointmentId).ToArray();
        if (requireLiveAuthorization)
        {
            foreach (var peer in peers)
            {
                if (peer.AuthenticationExpiresAt <= DateTimeOffset.UtcNow) throw new DomainAuthorizationException("Sessão participante expirada.");
                var actor = await authorization.RequireAsync(peer.Principal, appointmentId, ct);
                if (actor.UserId != peer.UserId || actor.ActorId != peer.ActorId || actor.IsPortal != peer.IsPortal)
                    throw new DomainAuthorizationException("A identidade de um participante mudou.");
            }
        }
        if (version != registry.RecordingVersion(appointmentId)) throw new DomainConflictException("A composição da chamada está mudando. Tente novamente.");
        return new(version, peers.Select(p => new RecordingPresenceActor(p.ConnectionId, p.UserId, p.ActorId, p.IsPortal, p.AuthenticationExpiresAt)).ToArray());
    }
}

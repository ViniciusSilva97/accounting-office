using System.Security.Claims;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure.Appointments;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Api.Video;

public sealed record VideoPeer(string ConnectionId, Guid AppointmentId, Guid UserId, bool IsPortal,
    ClaimsPrincipal Principal, DateTimeOffset AuthenticationExpiresAt, Guid ActorId = default, string Name = "Participante");

// Ephemeral signaling state for a single application instance; never stores SDP or ICE.
public sealed class VideoRoomRegistry(IOptions<AppointmentVideoOptions>? options = null)
{
    public const int MaximumGroupParticipants = 4;
    private bool GroupEnabled => options?.Value.GroupEnabled == true;
    private readonly object _sync = new();
    private readonly Dictionary<string, VideoPeer> _peers = [];
    private readonly Dictionary<Guid, string> _recordingVersions = [];
    private readonly Dictionary<string, (DateTimeOffset Since, int Count)> _rates = [];

    public (VideoPeer Self, VideoPeer? Other, VideoPeer[] Others) Join(VideoPeer peer)
    {
        lock (_sync)
        {
            if (_peers.TryGetValue(peer.ConnectionId, out var previous)
                && (previous.AppointmentId != peer.AppointmentId || previous.UserId != peer.UserId
                    || previous.ActorId != peer.ActorId || previous.IsPortal != peer.IsPortal))
                throw new DomainAuthorizationException("Saia da chamada atual antes de entrar em outra sala.");
            var others = OthersUnsafe(peer);
            if (others.Any(item => item.UserId == peer.UserId
                || (item.IsPortal == peer.IsPortal && (item.ActorId == default ? item.UserId : item.ActorId)
                    == (peer.ActorId == default ? peer.UserId : peer.ActorId))
                || !GroupEnabled && item.IsPortal == peer.IsPortal))
                throw new DomainConflictException("Você já participa desta chamada em outra aba ou dispositivo. Saia da chamada anterior.");
            if (others.Length >= (GroupEnabled ? MaximumGroupParticipants : 2))
                throw new DomainConflictException("A chamada atingiu o limite de participantes. Continue pelo chat.");
            if (!_peers.ContainsKey(peer.ConnectionId) && _peers.Count >= 64)
                throw new DomainConflictException("As chamadas estão ocupadas. Continue pelo chat e tente novamente.");
            if (!_peers.ContainsKey(peer.ConnectionId)) _recordingVersions[peer.AppointmentId] = Guid.NewGuid().ToString("N");
            _peers[peer.ConnectionId] = peer;
            return (peer, others.FirstOrDefault(), others);
        }
    }

    public VideoPeer Require(string connectionId)
    {
        lock (_sync) return _peers.GetValueOrDefault(connectionId)
            ?? throw new DomainAuthorizationException("Entre na chamada antes de enviar sinais.");
    }

    public (VideoPeer Sender, VideoPeer Receiver) Pair(string senderId, string receiverId)
    {
        lock (_sync)
        {
            if (senderId == receiverId || !_peers.TryGetValue(senderId, out var sender) || !_peers.TryGetValue(receiverId, out var receiver)
                || sender.AppointmentId != receiver.AppointmentId || !GroupEnabled && sender.IsPortal == receiver.IsPortal)
                throw new DomainAuthorizationException("O participante não pertence a esta chamada.");
            var now = DateTimeOffset.UtcNow;
            (DateTimeOffset Since, int Count) rate = _rates.GetValueOrDefault(senderId, (now, 0));
            if (now - rate.Since >= TimeSpan.FromSeconds(10)) rate = (now, 0);
            if (rate.Count >= 240) throw new DomainValidationException("Aguarde antes de tentar reconectar a chamada.");
            _rates[senderId] = (rate.Since, rate.Count + 1);
            return (sender, receiver);
        }
    }

    public bool Contains(VideoPeer peer)
    {
        lock (_sync) return _peers.TryGetValue(peer.ConnectionId, out var current) && current == peer;
    }

    public VideoPeer[] Snapshot()
    {
        lock (_sync) return _peers.Values.ToArray();
    }

    public (VideoPeer? Removed, VideoPeer? Other, VideoPeer[] Others) Remove(string connectionId)
    {
        lock (_sync)
        {
            _rates.Remove(connectionId);
            if (!_peers.Remove(connectionId, out var peer)) return (null, null, []);
            var others = OthersUnsafe(peer);
            if (others.Length == 0) _recordingVersions.Remove(peer.AppointmentId);
            else _recordingVersions[peer.AppointmentId] = Guid.NewGuid().ToString("N");
            return (peer, others.FirstOrDefault(), others);
        }
    }

    public string RecordingVersion(Guid appointmentId)
    {
        lock (_sync) return _recordingVersions.GetValueOrDefault(appointmentId, "");
    }

    private VideoPeer[] OthersUnsafe(VideoPeer peer) => _peers.Values.Where(item =>
        item.AppointmentId == peer.AppointmentId && item.ConnectionId != peer.ConnectionId)
        .OrderBy(item => item.ConnectionId, StringComparer.Ordinal).ToArray();
}

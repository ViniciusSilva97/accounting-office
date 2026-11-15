using System.Security.Claims;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Api.Video;

public sealed record VideoPeer(string ConnectionId, Guid AppointmentId, Guid UserId, bool IsPortal,
    ClaimsPrincipal Principal, DateTimeOffset AuthenticationExpiresAt);

// Ephemeral signaling state for the current single-instance deployment; never stores SDP or ICE.
public sealed class VideoRoomRegistry
{
    private readonly object _sync = new();
    private readonly Dictionary<string, VideoPeer> _peers = [];
    private readonly Dictionary<string, (DateTimeOffset Since, int Count)> _rates = [];

    public (VideoPeer Self, VideoPeer? Other) Join(VideoPeer peer)
    {
        lock (_sync)
        {
            if (_peers.TryGetValue(peer.ConnectionId, out var previous)
                && (previous.AppointmentId != peer.AppointmentId || previous.UserId != peer.UserId))
                throw new DomainAuthorizationException("Saia da chamada atual antes de entrar em outra sala.");
            if (_peers.Values.Any(item => item.AppointmentId == peer.AppointmentId && item.IsPortal == peer.IsPortal
                && item.ConnectionId != peer.ConnectionId))
                throw new DomainConflictException("Você já participa desta chamada em outra aba ou dispositivo. Saia da chamada anterior.");
            if (!_peers.ContainsKey(peer.ConnectionId) && _peers.Count >= 64)
                throw new DomainConflictException("As chamadas estão ocupadas. Continue pelo chat e tente novamente.");
            _peers[peer.ConnectionId] = peer;
            return (peer, OtherUnsafe(peer));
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
            if (!_peers.TryGetValue(senderId, out var sender) || !_peers.TryGetValue(receiverId, out var receiver)
                || sender.AppointmentId != receiver.AppointmentId || sender.IsPortal == receiver.IsPortal)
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

    public (VideoPeer? Removed, VideoPeer? Other) Remove(string connectionId)
    {
        lock (_sync)
        {
            _rates.Remove(connectionId);
            return _peers.Remove(connectionId, out var peer) ? (peer, OtherUnsafe(peer)) : (null, null);
        }
    }

    private VideoPeer? OtherUnsafe(VideoPeer peer) => _peers.Values.SingleOrDefault(item =>
        item.AppointmentId == peer.AppointmentId && item.IsPortal != peer.IsPortal);
}

using System.Security.Claims;
using System.Text.Json;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.SignalR;

namespace AccountingOffice.Api.Video;

public sealed class VideoSessionCoordinator(VideoRoomRegistry registry, VideoAuthorization authorization,
    IAppointmentVideoMediaAdapter media, IHubContext<AppointmentVideoHub, IAppointmentVideoClient> hub)
{
    public async Task<VideoJoinResult> JoinAsync(ClaimsPrincipal principal, string connectionId,
        Guid appointmentId, DateTimeOffset authenticationExpiresAt, CancellationToken ct, int protocolVersion = 1)
    {
        if (!media.Enabled) throw new DomainValidationException("A chamada de vídeo ainda não foi ativada pelo escritório.");
        if (media.GroupEnabled && protocolVersion < 2)
            throw new DomainValidationException("Atualize a página para entrar na chamada em grupo.");
        if (authenticationExpiresAt <= DateTimeOffset.UtcNow) throw new DomainAuthorizationException("Sessão encerrada.");
        var participant = await authorization.RequireAsync(principal, appointmentId, ct);
        var configuration = media.Configure(participant.Room);
        var joined = registry.Join(new(connectionId, appointmentId, participant.UserId, participant.IsPortal,
            principal, authenticationExpiresAt, participant.ActorId, participant.Name));
        foreach (var other in joined.Others)
        {
            await hub.Clients.Client(other.ConnectionId).PeerDetails(Describe(joined.Self));
            await hub.Clients.Client(other.ConnectionId).PeerJoined(connectionId);
        }
        return new(connectionId, joined.Other?.ConnectionId, participant.IsPortal, configuration,
            joined.Others.Select(Describe).ToArray(), media.GroupEnabled);
    }

    public async Task SignalAsync(string connectionId, string receiverId, VideoSignal signal, CancellationToken ct)
    {
        ValidateSignal(signal);
        var pair = registry.Pair(connectionId, receiverId);
        await RequirePeerAsync(pair.Sender, ct);
        await RequirePeerAsync(pair.Receiver, ct);
        if (!registry.Contains(pair.Sender) || !registry.Contains(pair.Receiver))
            throw new DomainAuthorizationException("O participante saiu da chamada.");
        await hub.Clients.Client(receiverId).ReceiveSignal(new(connectionId, signal));
    }

    public Task HeartbeatAsync(string connectionId, CancellationToken ct) => RequirePeerAsync(registry.Require(connectionId), ct);

    public async Task RevalidateAsync(CancellationToken ct)
    {
        foreach (var peer in registry.Snapshot())
        {
            try { await RequirePeerAsync(peer, ct); }
            catch (DomainException) { /* RequirePeerAsync removed the revoked participant. */ }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                await CloseAllAsync();
                throw;
            }
        }
    }

    public async Task CloseAllAsync()
    {
        var peers = registry.Snapshot();
        foreach (var peer in peers) registry.Remove(peer.ConnectionId);
        if (peers.Length > 0) await hub.Clients.Clients(peers.Select(peer => peer.ConnectionId).ToArray()).Closed();
    }

    public async Task LeaveAsync(string connectionId)
    {
        var removed = registry.Remove(connectionId);
        foreach (var other in removed.Others) await hub.Clients.Client(other.ConnectionId).PeerLeft(connectionId);
    }

    private async Task RequirePeerAsync(VideoPeer peer, CancellationToken ct)
    {
        try
        {
            if (!media.Enabled || peer.AuthenticationExpiresAt <= DateTimeOffset.UtcNow)
                throw new DomainAuthorizationException("Sessão encerrada.");
            await authorization.RequireAsync(peer.Principal, peer.AppointmentId, ct);
        }
        catch (DomainException)
        {
            if (registry.Contains(peer))
            {
                await LeaveAsync(peer.ConnectionId);
                await hub.Clients.Client(peer.ConnectionId).Closed();
            }
            throw;
        }
    }

    private static VideoPeerDescription Describe(VideoPeer peer) => new(peer.ConnectionId, peer.Name, peer.IsPortal);

    private static void ValidateSignal(VideoSignal? signal)
    {
        if (signal is null || string.IsNullOrWhiteSpace(signal.Data) || signal.Data.Length > 48000
            || signal.Kind is not ("offer" or "answer" or "ice"))
            throw new DomainValidationException("Sinal de chamada inválido.");
        if (signal.Kind != "ice") return;
        try
        {
            using var json = JsonDocument.Parse(signal.Data);
            if (signal.Data.Length > 4096 || json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty("candidate", out var candidate)
                || candidate.ValueKind != JsonValueKind.String || candidate.GetString()!.Length > 2048)
                throw new DomainValidationException("Candidato de conexão inválido.");
        }
        catch (JsonException) { throw new DomainValidationException("Candidato de conexão inválido."); }
    }
}

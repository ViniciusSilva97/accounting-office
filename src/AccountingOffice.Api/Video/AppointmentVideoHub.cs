using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace AccountingOffice.Api.Video;

public sealed record VideoSignal(string Kind, string Data);
public sealed record VideoSignalEnvelope(string From, VideoSignal Signal);
public sealed record VideoJoinResult(string ConnectionId, string? PeerId, bool Polite, VideoMediaConfiguration Media);

public interface IAppointmentVideoClient
{
    Task PeerJoined(string connectionId);
    Task PeerLeft(string connectionId);
    Task ReceiveSignal(VideoSignalEnvelope message);
    Task Closed();
}

[Authorize(Policy = "AppointmentRoom")]
public sealed class AppointmentVideoHub(VideoSessionCoordinator sessions) : Hub<IAppointmentVideoClient>
{
    public async Task<VideoJoinResult> Join(Guid appointmentId)
    {
        var ticket = await Context.GetHttpContext()!.AuthenticateAsync();
        try
        {
            return await sessions.JoinAsync(Context.User!, Context.ConnectionId, appointmentId,
                ticket.Properties?.ExpiresUtc ?? DateTimeOffset.UtcNow, Context.ConnectionAborted);
        }
        catch (DomainException exception) { throw new HubException(exception.Message); }
    }

    public async Task Signal(string receiverId, VideoSignal signal)
    {
        try { await sessions.SignalAsync(Context.ConnectionId, receiverId, signal, Context.ConnectionAborted); }
        catch (DomainException exception) { throw new HubException(exception.Message); }
    }

    public async Task Heartbeat()
    {
        try { await sessions.HeartbeatAsync(Context.ConnectionId, Context.ConnectionAborted); }
        catch (DomainException exception) { throw new HubException(exception.Message); }
    }

    public Task Leave() => sessions.LeaveAsync(Context.ConnectionId);

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await sessions.LeaveAsync(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}

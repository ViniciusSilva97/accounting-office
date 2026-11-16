namespace AccountingOffice.Application.Appointments;

public sealed record VideoIceServer(string[] Urls, string Username, string Credential);
public sealed record VideoMediaConfiguration(VideoIceServer[] IceServers, string IceTransportPolicy, DateTimeOffset ExpiresAt);

public interface IAppointmentVideoMediaAdapter
{
    bool Enabled { get; }
    bool GroupEnabled { get; }
    bool LocalTesting { get; }
    VideoMediaConfiguration Configure(AppointmentRoomContext room);
}


using System.Security.Cryptography;
using System.Text;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Common;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Appointments;

public sealed class WebRtcMediaAdapter(IOptions<AppointmentVideoOptions> options) : IAppointmentVideoMediaAdapter
{
    public bool Enabled => options.Value.Enabled;
    public bool GroupEnabled => Enabled && options.Value.GroupEnabled;
    public bool LocalTesting => options.Value.LocalTesting;

    public VideoMediaConfiguration Configure(AppointmentRoomContext room)
    {
        if (!Enabled) throw new DomainValidationException("A chamada de vídeo ainda não foi ativada pelo escritório.");
        var expiresAt = room.EndsAt;
        if (LocalTesting) return new([], "all", expiresAt);
        // coturn TURN REST credentials: expiry + opaque nonce, without client/user identifiers.
        var username = $"{expiresAt.ToUnixTimeSeconds()}:{Guid.NewGuid():N}";
        var password = Convert.ToBase64String(HMACSHA1.HashData(Encoding.UTF8.GetBytes(options.Value.TurnSharedSecret),
            Encoding.UTF8.GetBytes(username)));
        return new([new(options.Value.TurnUrls.ToArray(), username, password)], "relay", expiresAt);
    }
}


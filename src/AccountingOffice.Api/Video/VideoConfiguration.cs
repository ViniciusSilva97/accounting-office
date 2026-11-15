using AccountingOffice.Infrastructure.Appointments;
using System.Net;

namespace AccountingOffice.Api.Video;

public static class VideoConfiguration
{
    public static IServiceCollection AddAppointmentVideo(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<AppointmentVideoOptions>()
            .Validate(options => !options.Enabled || options.LocalTesting || Origin(configuration)?.Scheme == Uri.UriSchemeHttps,
                "Ative o vídeo somente com Realtime:PublicOrigin configurada como a origem HTTPS pública.")
            .Validate(options => !options.LocalTesting || (environment.IsDevelopment()
                && Origin(configuration) is { } origin && IsLocalTestOrigin(origin)),
                "LocalTesting exige Development e origem canônica loopback ou IPv4 privado com HTTPS, sem caminho ou parâmetros.")
            .ValidateOnStart();
        services.AddSingleton<VideoRoomRegistry>();
        services.AddScoped<VideoAuthorization>();
        services.AddScoped<VideoSessionCoordinator>();
        services.AddHostedService<VideoSessionWorker>();
        services.AddSignalR().AddHubOptions<AppointmentVideoHub>(options =>
        {
            options.MaximumReceiveMessageSize = 65536;
            options.MaximumParallelInvocationsPerClient = 1;
        });
        return services;
    }

    private static Uri? Origin(IConfiguration configuration) =>
        Uri.TryCreate(configuration["Realtime:PublicOrigin"], UriKind.Absolute, out var origin)
        && origin.AbsolutePath == "/" && string.IsNullOrEmpty(origin.UserInfo)
        && string.IsNullOrEmpty(origin.Query) && string.IsNullOrEmpty(origin.Fragment)
        && origin.GetLeftPart(UriPartial.Authority) == configuration["Realtime:PublicOrigin"] ? origin : null;

    private static bool IsLoopback(Uri origin) => origin.IdnHost == "localhost"
        || (IPAddress.TryParse(origin.IdnHost.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));

    private static bool IsLocalTestOrigin(Uri origin)
    {
        if (IsLoopback(origin)) return origin.Scheme is "http" or "https";
        if (origin.Scheme != Uri.UriSchemeHttps
            || !IPAddress.TryParse(origin.IdnHost, out var ip)
            || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var address = ip.GetAddressBytes();
        return address[0] == 10
            || (address[0] == 172 && address[1] is >= 16 and <= 31)
            || (address[0] == 192 && address[1] == 168);
    }

    public static IEndpointRouteBuilder MapAppointmentVideo(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<AppointmentVideoHub>("/api/video/hub", options => options.CloseOnAuthenticationExpiration = true);
        return endpoints;
    }
}


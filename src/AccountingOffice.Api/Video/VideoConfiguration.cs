using AccountingOffice.Infrastructure.Appointments;

namespace AccountingOffice.Api.Video;

public static class VideoConfiguration
{
    public static IServiceCollection AddAppointmentVideo(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppointmentVideoOptions>().Validate(options => !options.Enabled
            || (Uri.TryCreate(configuration["Realtime:PublicOrigin"], UriKind.Absolute, out var origin)
                && origin.Scheme == Uri.UriSchemeHttps && origin.AbsolutePath == "/" && string.IsNullOrEmpty(origin.UserInfo)
                && string.IsNullOrEmpty(origin.Query) && string.IsNullOrEmpty(origin.Fragment)
                && origin.GetLeftPart(UriPartial.Authority) == configuration["Realtime:PublicOrigin"]),
            "Ative o vídeo somente com Realtime:PublicOrigin configurada como a origem HTTPS pública.").ValidateOnStart();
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

    public static IEndpointRouteBuilder MapAppointmentVideo(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<AppointmentVideoHub>("/api/video/hub", options => options.CloseOnAuthenticationExpiration = true);
        return endpoints;
    }
}

using AccountingOffice.Application.Appointments;
using AccountingOffice.Infrastructure.Recordings;

namespace AccountingOffice.Api.Video;

public static class RecordingCaptureConfiguration
{
    public static IServiceCollection AddRecordingCapture(this IServiceCollection services, IConfiguration configuration, IWebHostEnvironment environment)
    {
        services.AddScoped<IRecordingPresence, RegistryRecordingPresence>();
        services.PostConfigure<RecordingCaptureOptions>(o => { if (!configuration.GetValue<bool>("AppointmentVideo:Enabled")) o.Enabled = false; });
        services.AddOptions<RecordingCaptureOptions>().Validate(o => !o.Enabled || (environment.IsDevelopment()
            && configuration.GetValue<bool>("AppointmentVideo:Enabled") && configuration.GetValue<bool>("AppointmentVideo:LocalTesting")),
            "A captura inicial exige Development e o perfil de vídeo local. Homologue antes de disponibilizar gravações.");
        services.AddOptions<RecordingCaptureOptions>().Validate(o => !o.Enabled || !Path.GetFullPath(o.RootPath)
            .StartsWith(Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot")), StringComparison.OrdinalIgnoreCase),
            "Armazene os blocos de gravação fora de wwwroot.");
        return services;
    }
}

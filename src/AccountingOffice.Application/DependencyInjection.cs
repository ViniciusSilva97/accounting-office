using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingOffice.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<IApplicationClock, SystemApplicationClock>();
        services.AddScoped<BootstrapOfficeHandler>();
        services.AddScoped<RegisterClientHandler>();
        services.AddScoped<CompleteOnboardingTaskHandler>();
        services.AddScoped<AddClientContactHandler>();
        services.AddScoped<GetClientHandler>();
        services.AddScoped<ListClientsHandler>();
        services.AddScoped<ListClientAuditHandler>();
        return services;
    }
}

using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.ServiceRequests;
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
        services.AddScoped<IssuePortalInvitationHandler>();
        services.AddScoped<GetPortalInvitationHandler>();
        services.AddScoped<ActivatePortalInvitationHandler>();
        services.AddScoped<GetPortalClientHandler>();
        services.AddScoped<GetClientHandler>();
        services.AddScoped<ListClientsHandler>();
        services.AddScoped<ListClientAuditHandler>();
        services.AddScoped<OpenServiceRequestHandler>();
        services.AddScoped<ListPortalServiceRequestsHandler>();
        services.AddScoped<ListClientServiceRequestsHandler>();
        services.AddScoped<TriageServiceRequestHandler>();
        services.AddScoped<AddPortalRequestCommentHandler>();
        services.AddScoped<AddOfficeRequestCommentHandler>();
        services.AddScoped<RequestServiceRequestApprovalHandler>();
        services.AddScoped<DecideServiceRequestApprovalHandler>();
        return services;
    }
}

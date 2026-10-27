using AccountingOffice.Application.Abstractions;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccountingOffice.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<AccountingOfficeDbContext>(
            options => options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(AccountingOfficeDbContext).Assembly.FullName)));
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 10;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddSignInManager()
            .AddEntityFrameworkStores<AccountingOfficeDbContext>()
            .AddDefaultTokenProviders();
        services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, AccountingClaimsPrincipalFactory>();
        services.AddScoped<IIdentityProvisioner, IdentityProvisioner>();
        services.AddScoped<IExternalIdentityProvisioner, ExternalIdentityProvisioner>();
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<ITeamMemberRepository, TeamMemberRepository>();
        services.AddScoped<IOfficeRepository, OfficeRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<ISecurityAuditRepository, SecurityAuditRepository>();
        services.AddScoped<IServiceRequestRepository, ServiceRequestRepository>();
        services.AddScoped<ISupportConversationRepository, SupportConversationRepository>();
        services.AddScoped<IClientDocumentRepository, ClientDocumentRepository>();
        services.AddScoped<IBusinessFileRepository, BusinessFileRepository>();
        services.AddScoped<IInternalNotificationRepository, InternalNotificationRepository>();
        services.AddSingleton<IClientDocumentStorage, LocalClientDocumentStorage>();
        services.AddSingleton<IBusinessFileStorage, LocalBusinessFileStorage>();
        services.AddScoped<IUnitOfWork>(provider =>
            provider.GetRequiredService<AccountingOfficeDbContext>());
        return services;
    }
}


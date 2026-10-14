using AccountingOffice.Application.Abstractions;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Persistence.Repositories;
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
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<ITeamMemberRepository, TeamMemberRepository>();
        services.AddScoped<IOfficeRepository, OfficeRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IUnitOfWork>(provider =>
            provider.GetRequiredService<AccountingOfficeDbContext>());
        return services;
    }
}

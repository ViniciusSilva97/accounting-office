using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AccountingOffice.IntegrationTests;

internal static class TestDatabase
{
    private const string DefaultConnection =
        "Host=localhost;Port=5432;Database=accounting_test;Username=accounting;Password=accounting";

    private static string Connection(string? requested) =>
        requested ?? Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION") ?? DefaultConnection;

    public static void Configure(IWebHostBuilder builder, string? requested = null)
    {
        var connection = Connection(requested);
        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:AccountingOffice"] = connection }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AccountingOfficeDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AccountingOfficeDbContext>>();
            services.AddDbContext<AccountingOfficeDbContext>(options => options.UseNpgsql(connection));
        });
    }

    public static async Task ResetAsync(IServiceProvider services, string? requested = null)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        if (db.Database.GetConnectionString() != Connection(requested))
            throw new InvalidOperationException("A conexão efetiva difere do banco de testes solicitado.");

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }
}

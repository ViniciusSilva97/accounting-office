using System.Net;
using AccountingOffice.Api.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(true, true, true, false)]
    public async Task Proxy_headers_only_change_scheme_and_cookie_security_for_the_explicit_trusted_proxy(
        bool enabled, bool trusted, bool mismatchedHeaders, bool secure)
    {
        await using var s = await OfficeScenario.CreateAsync(withOtherClient: false);
        await using var factory = s.Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ReverseProxy:Enabled"] = enabled.ToString(),
                ["ReverseProxy:KnownProxy"] = trusted ? "172.30.43.2" : "172.30.43.3",
            }));
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, ProxyRequestFixture>());
        });
        using var browser = Browser(factory);
        browser.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        browser.DefaultRequestHeaders.Add("X-Forwarded-For", mismatchedHeaders ? "198.51.100.7, 198.51.100.8" : "198.51.100.7");
        var response = await Login(browser, "admin@example.com", "Admin#2026");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookies = string.Join(";", response.Headers.GetValues("Set-Cookie"));
        Assert.Equal(secure, cookies.Contains("; secure", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(secure ? "https" : "http", Assert.Single(response.Headers.GetValues("X-Test-Scheme")));
        Assert.Equal(secure ? "198.51.100.7" : "172.30.43.2", Assert.Single(response.Headers.GetValues("X-Test-Remote")));
    }

    [Fact]
    public void Proxy_configuration_rejects_wildcard_addresses_and_preserves_a_single_known_proxy()
    {
        foreach (var address in new[] { "", "invalid", "0.0.0.0", "::" })
        {
            var services = new ServiceCollection();
            services.AddOfficeProxy(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["ReverseProxy:Enabled"] = "true", ["ReverseProxy:KnownProxy"] = address }).Build());
            using var provider = services.BuildServiceProvider();
            Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<OfficeProxyOptions>>().Value);
        }
        var valid = new ServiceCollection();
        valid.AddOfficeProxy(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ReverseProxy:Enabled"] = "true", ["ReverseProxy:KnownProxy"] = "172.30.43.2" }).Build());
        using var configured = valid.BuildServiceProvider();
        var headers = configured.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        Assert.Equal(IPAddress.Parse("172.30.43.2"), Assert.Single(headers.KnownProxies));
        Assert.Empty(headers.KnownIPNetworks); Assert.Equal(1, headers.ForwardLimit); Assert.True(headers.RequireHeaderSymmetry);
    }

    private sealed class ProxyRequestFixture : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, proceed) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse("172.30.43.2");
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["X-Test-Scheme"] = context.Request.Scheme;
                    context.Response.Headers["X-Test-Remote"] = context.Connection.RemoteIpAddress!.ToString();
                    return Task.CompletedTask;
                });
                await proceed();
            });
            next(app);
        };
    }
}

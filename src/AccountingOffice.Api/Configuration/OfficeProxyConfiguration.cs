using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Api.Configuration;

public sealed class OfficeProxyOptions
{
    public const string SectionName = "ReverseProxy";
    public bool Enabled { get; set; }
    public string KnownProxy { get; set; } = "";
}

public static class OfficeProxyConfiguration
{
    public static IServiceCollection AddOfficeProxy(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OfficeProxyOptions>().Bind(configuration.GetSection(OfficeProxyOptions.SectionName))
            .Validate(options => !options.Enabled || (IPAddress.TryParse(options.KnownProxy, out var ip)
                && !ip.Equals(IPAddress.Any) && !ip.Equals(IPAddress.IPv6Any)),
                "Configure o endereço IP exato do proxy confiável antes de ativar ReverseProxy.")
            .ValidateOnStart();
        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<OfficeProxyOptions>>((headers, configured) =>
        {
            headers.ForwardedHeaders = ForwardedHeaders.None;
            headers.KnownProxies.Clear(); headers.KnownIPNetworks.Clear();
            if (!configured.Value.Enabled) return;
            headers.KnownProxies.Add(IPAddress.Parse(configured.Value.KnownProxy));
            headers.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            headers.ForwardLimit = 1;
            headers.RequireHeaderSymmetry = true;
        });
        return services;
    }

    public static IApplicationBuilder UseOfficeProxy(this IApplicationBuilder app)
    {
        if (app.ApplicationServices.GetRequiredService<IOptions<OfficeProxyOptions>>().Value.Enabled)
            app.UseForwardedHeaders();
        return app;
    }
}

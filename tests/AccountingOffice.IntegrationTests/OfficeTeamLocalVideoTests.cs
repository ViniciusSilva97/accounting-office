using AccountingOffice.Api.Video;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Infrastructure.Appointments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Theory]
    [InlineData("Development", "http://localhost:8080", true)]
    [InlineData("Development", "http://127.0.0.1:8080", true)]
    [InlineData("Development", "http://[::1]:8080", true)]
    [InlineData("Development", "https://localhost:8443", true)]
    [InlineData("Production", "https://localhost", false)]
    [InlineData("Testing", "http://localhost:8080", false)]
    [InlineData("Staging", "https://localhost", false)]
    [InlineData("Development", "http://192.168.1.20:8080", false)]
    [InlineData("Development", "https://office.example.com", false)]
    [InlineData("Development", "http://localhost.evil.example:8080", false)]
    [InlineData("Development", "http://user@localhost:8080", false)]
    [InlineData("Development", "http://localhost:8080/path", false)]
    [InlineData("Development", "http://localhost:8080?query=1", false)]
    [InlineData("Development", "http://localhost:8080/", false)]
    [InlineData("Development", "ftp://localhost", false)]
    [InlineData("Development", "https://192.168.3.4:8443", true)]
    [InlineData("Development", "https://10.0.0.1", true)]
    [InlineData("Development", "https://172.16.0.1", true)]
    [InlineData("Development", "https://172.31.255.254:8443", true)]
    [InlineData("Production", "https://192.168.3.4:8443", false)]
    [InlineData("Staging", "https://192.168.3.4:8443", false)]
    [InlineData("Testing", "https://192.168.3.4:8443", false)]
    [InlineData("Development", "https://172.15.255.254", false)]
    [InlineData("Development", "https://172.32.0.1", false)]
    [InlineData("Development", "https://192.169.0.1", false)]
    [InlineData("Development", "https://100.64.0.1", false)]
    [InlineData("Development", "https://169.254.1.2", false)]
    [InlineData("Development", "https://8.8.8.8", false)]
    [InlineData("Development", "https://[fd00::1]", false)]
    [InlineData("Development", "https://[::ffff:192.168.3.4]", false)]
    [InlineData("Development", "https://192.168.3.4:8443/", false)]
    [InlineData("Development", "https://192.168.3.4:8443/path", false)]
    [InlineData("Development", "https://user@192.168.3.4:8443", false)]
    [InlineData("Development", "https://192.168.3.4:8443?x=1", false)]
    [InlineData("Development", "https://192.168.3.4:8443#x", false)]
    [InlineData("Development", "http://10.0.0.1", false)]
    [InlineData("Development", "http://172.16.0.1", false)]
    public void Direct_local_video_requires_development_and_a_canonical_local_origin(string environment, string origin, bool allowed)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AppointmentVideo:Enabled"] = "true", ["AppointmentVideo:LocalTesting"] = "true", ["Realtime:PublicOrigin"] = origin,
        }).Build();
        var services = new ServiceCollection();
        services.AddOptions<AppointmentVideoOptions>().Bind(configuration.GetSection(AppointmentVideoOptions.SectionName))
            .Validate(options => options.IsValid());
        services.AddAppointmentVideo(configuration, new LocalVideoEnvironment { EnvironmentName = environment });
        using var provider = services.BuildServiceProvider();
        if (allowed) Assert.True(provider.GetRequiredService<IOptions<AppointmentVideoOptions>>().Value.LocalTesting);
        else Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<AppointmentVideoOptions>>().Value);
    }

    [Fact]
    public void Local_adapter_uses_no_external_servers_and_standard_adapter_keeps_relay_required()
    {
        var room = new AppointmentRoomContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Empresa fictícia",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(30), TimeZoneInfo.Utc);
        var local = new WebRtcMediaAdapter(Options.Create(new AppointmentVideoOptions { Enabled = true, LocalTesting = true }));
        Assert.True(local.LocalTesting);
        var media = local.Configure(room);
        Assert.Equal("all", media.IceTransportPolicy); Assert.Empty(media.IceServers); Assert.Equal(room.EndsAt, media.ExpiresAt);
        var standard = TestVideoAdapter();
        Assert.False(standard.LocalTesting); Assert.Equal("relay", standard.Configure(room).IceTransportPolicy);
        Assert.Single(standard.Configure(room).IceServers);
        Assert.False(new AppointmentVideoOptions { Enabled = true }.IsValid());
    }

    private sealed class LocalVideoEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "AccountingOffice.Api";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

using AccountingOffice.Api.Security;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class PasswordResetEmailSenderTests
{
    [Fact]
    public async Task File_delivery_writes_the_link_in_development()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"accounting-office-password-reset-{Guid.NewGuid():N}");
        try
        {
            var options = Options.Create(
                new PasswordResetDeliveryOptions
                {
                    Mode = "File",
                    OutboxPath = directory,
                });
            var sender = new PasswordResetEmailSender(
                options,
                new TestEnvironment(Environments.Development));
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = "admin@example.com",
                FullName = "Administrador",
            };

            await sender.SendAsync(
                user,
                "https://example.test/account/reset-password?code=secret",
                CancellationToken.None);

            var messagePath = Assert.Single(Directory.GetFiles(directory));
            var message = await File.ReadAllTextAsync(
                messagePath,
                CancellationToken.None);
            Assert.Contains("Administrador", message);
            Assert.Contains("https://example.test/account/reset-password?code=secret", message);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task File_delivery_is_rejected_outside_development_or_testing()
    {
        var options = Options.Create(new PasswordResetDeliveryOptions { Mode = "File" });
        var sender = new PasswordResetEmailSender(
            options,
            new TestEnvironment(Environments.Production));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendAsync(
                new ApplicationUser { Id = Guid.NewGuid(), Email = "admin@example.com" },
                "https://example.test/reset",
                CancellationToken.None));
    }

    private sealed class TestEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "AccountingOffice.Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}


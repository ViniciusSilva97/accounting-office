using System.Net;
using System.Net.Mail;
using System.Text;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Api.Security;

public sealed class PasswordResetEmailSender(
    IOptions<PasswordResetDeliveryOptions> configuredOptions,
    IHostEnvironment environment) : IPasswordResetEmailSender
{
    public async Task SendAsync(
        ApplicationUser user,
        string resetUrl,
        CancellationToken cancellationToken)
    {
        var options = configuredOptions.Value;
        if (string.Equals(options.Mode, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            await SendSmtpAsync(options, user, resetUrl, cancellationToken);
            return;
        }

        if (!string.Equals(options.Mode, "File", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "PasswordReset:Mode deve ser File ou Smtp.");
        }

        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException(
                "A entrega de recuperação em arquivo é permitida apenas em desenvolvimento.");
        }

        await WriteDevelopmentMessageAsync(options, user, resetUrl, cancellationToken);
    }

    private static async Task SendSmtpAsync(
        PasswordResetDeliveryOptions options,
        ApplicationUser user,
        string resetUrl,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Smtp.Host)
            || string.IsNullOrWhiteSpace(options.FromEmail)
            || string.IsNullOrWhiteSpace(user.Email))
        {
            throw new InvalidOperationException(
                "A entrega SMTP de recuperação não foi configurada completamente.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(options.FromEmail, options.FromName),
            Subject = "Redefinição de senha — Accounting Office",
            Body = BuildBody(user.FullName, resetUrl),
            IsBodyHtml = false,
        };
        message.To.Add(new MailAddress(user.Email));

        using var client = new SmtpClient(options.Smtp.Host, options.Smtp.Port)
        {
            EnableSsl = options.Smtp.EnableSsl,
        };
        if (!string.IsNullOrWhiteSpace(options.Smtp.Username))
        {
            client.Credentials = new NetworkCredential(
                options.Smtp.Username,
                options.Smtp.Password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }

    private static async Task WriteDevelopmentMessageAsync(
        PasswordResetDeliveryOptions options,
        ApplicationUser user,
        string resetUrl,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetFullPath(options.OutboxPath);
        Directory.CreateDirectory(directory);
        var fileName = $"password-reset-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{user.Id:N}.txt";
        var path = Path.Combine(directory, fileName);
        await File.WriteAllTextAsync(
            path,
            BuildBody(user.FullName, resetUrl),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            cancellationToken);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static string BuildBody(string fullName, string resetUrl) =>
        $"""
        Olá, {fullName}.

        Foi solicitada a redefinição da sua senha no Accounting Office.
        Abra o endereço abaixo em até 30 minutos:

        {resetUrl}

        O link é pessoal e de uso único. Se você não fez a solicitação, ignore esta mensagem.
        """;
}


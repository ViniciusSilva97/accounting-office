using AccountingOffice.Infrastructure.Identity;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Api.Security;

[ExcludeFromCodeCoverage]
public static class AdminPasswordResetCommand
{
    public static async Task<int> RunAsync(
        IServiceProvider services,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        var email = ReadOption(arguments, "--email");
        if (string.IsNullOrWhiteSpace(email))
        {
            Console.Error.WriteLine(
                "Uso: reset-admin-password --email administrador@example.com");
            return 2;
        }

        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine(
                "Execute o comando em um terminal interativo para que a senha não seja exibida.");
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var auditRecorder = scope.ServiceProvider.GetRequiredService<PasswordResetAuditRecorder>();
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user?.UserKind != ApplicationUserKind.OfficeMember)
        {
            Console.Error.WriteLine("Administrador interno não encontrado.");
            return 1;
        }

        Console.Write("Nova senha: ");
        var password = ReadSecret();
        Console.Write("Confirme a nova senha: ");
        var confirmation = ReadSecret();
        if (!string.Equals(password, confirmation, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("As senhas não coincidem.");
            return 1;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                Console.Error.WriteLine($"{error.Code}: {error.Description}");
            }

            return 1;
        }

        await userManager.ResetAccessFailedCountAsync(user);
        await userManager.SetLockoutEndDateAsync(user, null);
        await auditRecorder.RecordAsync(
            user,
            "identity.password_reset_completed",
            "server_command",
            cancellationToken);
        Console.WriteLine("Senha administrativa redefinida e sessões anteriores invalidadas.");
        return 0;
    }

    private static string? ReadOption(IReadOnlyList<string> arguments, string name)
    {
        for (var index = 0; index < arguments.Count - 1; index++)
        {
            if (string.Equals(arguments[index], name, StringComparison.Ordinal))
            {
                return arguments[index + 1];
            }
        }

        return null;
    }

    private static string ReadSecret()
    {
        var value = new List<char>();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return new string([.. value]);
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Count > 0)
                {
                    value.RemoveAt(value.Count - 1);
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                value.Add(key.KeyChar);
            }
        }
    }
}


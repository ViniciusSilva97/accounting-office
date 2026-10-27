using System.Net.Mail;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Clients;

public sealed class ClientContact : Entity
{
    private ClientContact()
    {
    }

    internal ClientContact(Guid clientId, ClientContactData data, DateTimeOffset now)
    {
        ClientId = clientId;
        FullName = Required(data.FullName, 180, "O nome do contato é obrigatório.");
        Email = NormalizeEmail(data.Email);
        Phone = data.Phone?.Trim() ?? string.Empty;
        if (Phone.Length > 30)
        {
            throw new DomainValidationException(
                "O telefone do contato deve ter no máximo 30 caracteres.");
        }

        if (!Enum.IsDefined(data.Role))
        {
            throw new DomainValidationException("A área do contato é inválida.");
        }

        Role = data.Role;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid ClientId { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public ClientContactRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    internal static string NormalizeEmail(string value)
    {
        var email = Required(value, 320, "O e-mail do contato é obrigatório.")
            .ToLowerInvariant();
        if (!MailAddress.TryCreate(email, out var address)
            || !string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainValidationException("Informe um e-mail de contato válido.");
        }

        return email;
    }

    private static string Required(string value, int maxLength, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new DomainValidationException(
                $"O valor deve ter no máximo {maxLength} caracteres.");
        }

        return trimmed;
    }
}


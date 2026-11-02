using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Identity;

public enum TeamRole
{
    Admin,
    Accountant,
    Analyst,
    Viewer,
}

public sealed class TeamMember : Entity
{
    private TeamMember()
    {
    }

    public TeamMember(
        Guid officeId,
        string email,
        string fullName,
        TeamRole role,
        DateTimeOffset now)
    {
        if (officeId == Guid.Empty)
        {
            throw new DomainValidationException("O usuário deve pertencer a um escritório.");
        }

        OfficeId = officeId;
        Email = Required(email, "O e-mail do usuário é obrigatório.").ToLowerInvariant();
        FullName = Required(fullName, "O nome do usuário é obrigatório.");
        Role = role;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid OfficeId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public TeamRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool CanRegisterClients => IsActive && Role is TeamRole.Admin or TeamRole.Accountant;

    public bool ChangeAccess(TeamMember actor, TeamRole role, bool isActive, DateTimeOffset now)
    {
        if (!actor.IsActive || actor.Role != TeamRole.Admin || actor.OfficeId != OfficeId)
            throw new DomainAuthorizationException("Somente administradores ativos do escritório podem alterar acessos.");
        if (!Enum.IsDefined(role))
            throw new DomainValidationException("Perfil inválido.");
        if (Role == role && IsActive == isActive) return false;
        Role = role;
        IsActive = isActive;
        UpdatedAt = now;
        return true;
    }

    private static string Required(string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        return value.Trim();
    }
}

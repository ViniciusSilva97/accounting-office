using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Infrastructure.Identity;

public sealed class ExternalIdentityProvisioner(
    UserManager<ApplicationUser> userManager) : IExternalIdentityProvisioner
{
    public async Task<Guid> CreatePendingMfaAsync(
        Guid invitationId,
        Guid officeId,
        Guid clientId,
        Guid contactId,
        string email,
        string fullName,
        string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (existing.PortalInvitationId == invitationId
                && existing.UserKind == ApplicationUserKind.ClientContact
                && !existing.PortalAccessEnabled)
            {
                return existing.Id;
            }

            throw new DomainConflictException(
                "Já existe uma identidade vinculada a este e-mail.");
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            TeamMemberId = null,
            ClientContactId = contactId,
            ClientId = clientId,
            PortalInvitationId = invitationId,
            OfficeId = officeId,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            Role = null,
            UserKind = ApplicationUserKind.ClientContact,
            PortalAccessEnabled = false,
            LockoutEnabled = true,
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = string.Join(" ", result.Errors.Select(error => error.Description));
            throw new DomainValidationException(errors);
        }

        return user.Id;
    }
}


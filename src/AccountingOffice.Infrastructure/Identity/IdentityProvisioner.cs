using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Infrastructure.Identity;

public sealed class IdentityProvisioner(
    UserManager<ApplicationUser> userManager) : IIdentityProvisioner
{
    public async Task CreateAsync(
        Guid teamMemberId,
        Guid officeId,
        string email,
        string fullName,
        TeamRole role,
        string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            TeamMemberId = teamMemberId,
            OfficeId = officeId,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            Role = role,
            UserKind = ApplicationUserKind.OfficeMember,
            PortalAccessEnabled = false,
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = string.Join(" ", result.Errors.Select(error => error.Description));
            throw new DomainValidationException(errors);
        }
    }
}


using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Identity;

// A recuperação de senha não pode reativar um colaborador desativado.
public sealed class ActiveOfficeMemberConfirmation(AccountingOfficeDbContext db)
    : IUserConfirmation<ApplicationUser>
{
    public Task<bool> IsConfirmedAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        if (user.UserKind != ApplicationUserKind.OfficeMember)
            return Task.FromResult(true); // Portal mantém seu fluxo próprio de convite/MFA.
        return db.TeamMembers.AsNoTracking().AnyAsync(member =>
            member.Id == user.TeamMemberId && member.OfficeId == user.OfficeId && member.IsActive);
    }
}

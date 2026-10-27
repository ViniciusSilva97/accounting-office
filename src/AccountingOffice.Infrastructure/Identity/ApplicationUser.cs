using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Infrastructure.Identity;

public enum ApplicationUserKind
{
    OfficeMember,
    ClientContact,
}

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public Guid? TeamMemberId { get; set; }
    public Guid? ClientContactId { get; set; }
    public Guid? ClientId { get; set; }
    public Guid? PortalInvitationId { get; set; }
    public Guid OfficeId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public TeamRole? Role { get; set; }
    public ApplicationUserKind UserKind { get; set; } = ApplicationUserKind.OfficeMember;
    public bool PortalAccessEnabled { get; set; }
}


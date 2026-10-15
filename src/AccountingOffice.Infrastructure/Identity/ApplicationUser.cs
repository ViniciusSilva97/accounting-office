using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public Guid TeamMemberId { get; set; }
    public Guid OfficeId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public TeamRole Role { get; set; }
}

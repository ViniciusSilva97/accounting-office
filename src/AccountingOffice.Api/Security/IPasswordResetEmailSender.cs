using AccountingOffice.Infrastructure.Identity;

namespace AccountingOffice.Api.Security;

public interface IPasswordResetEmailSender
{
    Task SendAsync(
        ApplicationUser user,
        string resetUrl,
        CancellationToken cancellationToken);
}


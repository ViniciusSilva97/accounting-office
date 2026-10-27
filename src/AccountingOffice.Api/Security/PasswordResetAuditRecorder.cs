using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Infrastructure.Identity;

namespace AccountingOffice.Api.Security;

public sealed class PasswordResetAuditRecorder(
    ISecurityAuditRepository securityAudit,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task RecordAsync(
        ApplicationUser user,
        string action,
        string channel,
        CancellationToken cancellationToken)
    {
        await securityAudit.AddAsync(
            new SecurityAuditEvent(
                user.OfficeId,
                user.Id,
                action,
                new { channel, user_kind = user.UserKind.ToString() },
                clock.UtcNow),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}


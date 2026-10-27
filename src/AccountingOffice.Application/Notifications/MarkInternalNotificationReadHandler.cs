using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.Notifications;

public sealed class MarkInternalNotificationReadHandler(
    IInternalNotificationRepository notifications,
    ITeamMemberRepository members,
    IUnitOfWork unitOfWork,
    IApplicationClock clock)
{
    public async Task HandleAsync(
        MarkInternalNotificationReadCommand command,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var notification = await notifications.GetAsync(
            command.NotificationId,
            cancellationToken)
            ?? throw new DomainNotFoundException("Notificação não encontrada.");
        if (notification.MarkRead(actor, clock.UtcNow))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}


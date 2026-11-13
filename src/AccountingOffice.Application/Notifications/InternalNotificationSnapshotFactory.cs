using AccountingOffice.Domain.Notifications;
using System.Globalization;

namespace AccountingOffice.Application.Notifications;

public static class InternalNotificationSnapshotFactory
{
    public static InternalNotificationSnapshot Create(
        InternalNotification notification,
        string clientName)
    {
        var (title, target) = notification.Type switch
        {
            InternalNotificationType.ServiceRequestOpened =>
                ("Nova solicitação do cliente", $"/clients/{notification.ClientId}/requests"),
            InternalNotificationType.ClientCommentAdded =>
                ("Novo comentário do cliente", $"/clients/{notification.ClientId}/requests"),
            InternalNotificationType.ApprovalDecided =>
                ("Cliente respondeu uma aprovação", $"/clients/{notification.ClientId}/requests"),
            InternalNotificationType.DocumentUploaded =>
                ("Novo documento recebido", $"/clients/{notification.ClientId}/documents"),
            InternalNotificationType.RequestDocumentLinked =>
                ("Documento vinculado a uma solicitação", $"/clients/{notification.ClientId}/requests"),
            InternalNotificationType.SupportConversationOpened =>
                ("Novo atendimento do cliente", $"/clients/{notification.ClientId}/support"),
            InternalNotificationType.SupportMessageAdded =>
                ("Nova mensagem no atendimento", $"/clients/{notification.ClientId}/support"),
            InternalNotificationType.ServiceRequestMentioned =>
                ("Você foi mencionado em uma solicitação", $"/clients/{notification.ClientId}/requests"),
            InternalNotificationType.FiscalRoutineDueToday =>
                ($"Prazo fiscal vence hoje · {notification.FiscalDueDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
                    FiscalTarget(notification)),
            InternalNotificationType.FiscalRoutineOverdue =>
                ($"Prazo fiscal em atraso · {notification.FiscalDueDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
                    FiscalTarget(notification)),
            InternalNotificationType.FiscalUnassignedDueToday =>
                ($"Rotina sem responsável habilitado · Vence hoje ({notification.FiscalDueDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})",
                    FiscalTarget(notification)),
            InternalNotificationType.FiscalUnassignedOverdue =>
                ($"Rotina sem responsável habilitado · Em atraso ({notification.FiscalDueDate?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})",
                    FiscalTarget(notification)),
            _ => (notification.Type.ToString(), $"/clients/{notification.ClientId}"),
        };
        return new InternalNotificationSnapshot(
            notification.Id,
            notification.ClientId,
            notification.Type,
            notification.ReferenceId,
            clientName,
            title,
            target,
            notification.CreatedAt,
            notification.ReadAt);
    }

    private static string FiscalTarget(InternalNotification notification) =>
        $"/clients/{notification.ClientId}/fiscal-routine"
        + (notification.FiscalPeriod is { } period
            ? $"?competencia={period.ToString("yyyy-MM", CultureInfo.InvariantCulture)}"
            : string.Empty);
}


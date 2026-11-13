using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Domain.Notifications;

public sealed class InternalNotification : Entity
{
    private InternalNotification()
    {
    }

    private InternalNotification(
        Guid officeId,
        Guid recipientId,
        Guid clientId,
        InternalNotificationType type,
        Guid referenceId,
        DateTimeOffset createdAt)
    {
        EnsureId(officeId, "A notificação deve pertencer a um escritório.");
        EnsureId(recipientId, "A notificação deve possuir um destinatário.");
        EnsureId(clientId, "A notificação deve pertencer a um cliente.");
        EnsureId(referenceId, "A notificação deve possuir uma referência.");
        if (!Enum.IsDefined(type))
        {
            throw new DomainValidationException("O tipo da notificação é inválido.");
        }

        OfficeId = officeId;
        RecipientId = recipientId;
        ClientId = clientId;
        Type = type;
        ReferenceId = referenceId;
        CreatedAt = createdAt;
    }

    public Guid OfficeId { get; private set; }
    public Guid RecipientId { get; private set; }
    public Guid ClientId { get; private set; }
    public InternalNotificationType Type { get; private set; }
    public Guid ReferenceId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public DateOnly? FiscalPeriod { get; private set; }
    public DateOnly? FiscalDueDate { get; private set; }

    public bool IsUnread => ReadAt is null;

    public static InternalNotification Create(
        Guid officeId,
        Guid recipientId,
        Guid clientId,
        InternalNotificationType type,
        Guid referenceId,
        DateTimeOffset createdAt)
    {
        if (type is InternalNotificationType.FiscalRoutineDueToday or InternalNotificationType.FiscalRoutineOverdue
            or InternalNotificationType.FiscalUnassignedDueToday or InternalNotificationType.FiscalUnassignedOverdue)
            throw new DomainValidationException("Use a rotina e o prazo para criar uma notificação fiscal.");
        return new(officeId, recipientId, clientId, type, referenceId, createdAt);
    }

    public static InternalNotification CreateFiscalDeadlineAlert(
        FiscalRoutine routine, Guid recipientId, DateOnly today, DateTimeOffset createdAt)
    {
        if (routine.AssigneeId != recipientId)
            throw new DomainValidationException("A notificação fiscal exige o responsável da rotina.");
        return CreateFiscalDeadlineNotification(routine, recipientId, today, createdAt,
            InternalNotificationType.FiscalRoutineDueToday, InternalNotificationType.FiscalRoutineOverdue);
    }

    public static InternalNotification CreateUnassignedFiscalDeadlineAlert(
        FiscalRoutine routine, TeamMember administrator, DateOnly today, DateTimeOffset createdAt)
    {
        if (!administrator.IsActive || administrator.Role != TeamRole.Admin || administrator.OfficeId != routine.OfficeId)
            throw new DomainAuthorizationException("O escalonamento exige um administrador ativo do próprio escritório.");
        return CreateFiscalDeadlineNotification(routine, administrator.Id, today, createdAt,
            InternalNotificationType.FiscalUnassignedDueToday, InternalNotificationType.FiscalUnassignedOverdue);
    }

    private static InternalNotification CreateFiscalDeadlineNotification(
        FiscalRoutine routine, Guid recipientId, DateOnly today, DateTimeOffset createdAt,
        InternalNotificationType todayType, InternalNotificationType overdueType)
    {
        if (routine.IsComplete || routine.DueDate is not { } due || due > today)
            throw new DomainValidationException("A rotina deve estar aberta e vencer hoje ou estar em atraso.");
        var type = due == today ? todayType : overdueType;
        return new InternalNotification(routine.OfficeId, recipientId, routine.ClientId, type, routine.Id, createdAt)
        {
            FiscalPeriod = routine.Period,
            FiscalDueDate = due,
        };
    }

    public bool MarkRead(TeamMember actor, DateTimeOffset now)
    {
        if (!actor.IsActive || actor.OfficeId != OfficeId || actor.Id != RecipientId)
        {
            throw new DomainAuthorizationException(
                "Você não pode alterar esta notificação.");
        }

        if (ReadAt is not null)
        {
            return false;
        }

        ReadAt = now;
        return true;
    }

    private static void EnsureId(Guid value, string message)
    {
        if (value == Guid.Empty)
        {
            throw new DomainValidationException(message);
        }
    }
}

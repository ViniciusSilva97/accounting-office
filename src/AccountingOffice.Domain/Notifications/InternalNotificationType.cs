namespace AccountingOffice.Domain.Notifications;

public enum InternalNotificationType
{
    ServiceRequestOpened,
    ClientCommentAdded,
    ApprovalDecided,
    DocumentUploaded,
    RequestDocumentLinked,
    SupportConversationOpened,
    SupportMessageAdded,
    ServiceRequestMentioned,
    FiscalRoutineDueToday,
    FiscalRoutineOverdue,
    FiscalUnassignedDueToday,
    FiscalUnassignedOverdue,
}


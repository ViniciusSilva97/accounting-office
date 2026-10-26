namespace AccountingOffice.Domain.Support;

public enum SupportConversationStatus
{
    WaitingOffice,
    WaitingClient,
    Closed,
}

public enum SupportActorKind
{
    ClientContact,
    OfficeMember,
}

public enum SupportConversationEntryType
{
    Opened,
    MessageAdded,
    Closed,
    Reopened,
}

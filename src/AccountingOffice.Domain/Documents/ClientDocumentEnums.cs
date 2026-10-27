namespace AccountingOffice.Domain.Documents;

public enum ClientDocumentCategory
{
    Other,
    Corporate,
    Accounting,
    Fiscal,
    Payroll,
    Financial,
}

public enum ClientDocumentStatus
{
    Received,
    UnderReview,
    ReadyForDelivery,
    Delivered,
}

public enum ClientDocumentActorKind
{
    ClientContact,
    OfficeMember,
}

public enum ClientDocumentActivityType
{
    Uploaded,
    VersionAdded,
    Classified,
    ReviewCompleted,
    Delivered,
}


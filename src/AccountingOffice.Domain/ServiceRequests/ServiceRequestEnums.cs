namespace AccountingOffice.Domain.ServiceRequests;

public enum ServiceRequestType
{
    General,
    Document,
    Fiscal,
    Accounting,
    Payroll,
}

public enum ServiceRequestKind
{
    PayrollAdmission = 1,
}

public enum OfficeIntakeChannel
{
    Phone,
    InPerson,
    Message,
    Email,
}

public enum ServiceRequestPriority
{
    Normal,
    High,
    Urgent,
}

public enum ServiceRequestStatus
{
    Open,
    InProgress,
    WaitingClient,
    Resolved,
    Cancelled,
}

public enum ServiceRequestActorKind
{
    ClientContact,
    OfficeMember,
}

public enum ServiceRequestActivityType
{
    Opened,
    Triaged,
    Commented,
    ApprovalRequested,
    Approved,
    Rejected,
    DocumentLinked,
    DocumentUnlinked,
    AdmissionReviewed,
    EmploymentRecorded,
    ExternalProcessing,
    AdmissionReceipt,
    OfficeDecision,
    ReceiptHandedOff,
}

public enum ExternalAdmissionStatus
{
    AwaitingSend,
    Sent,
    Accepted,
    Rejected,
}

public enum ServiceRequestDocumentRole
{
    Supporting,
    Requested,
    Deliverable,
}

public enum ServiceRequestApprovalStatus
{
    NotRequested,
    Pending,
    Approved,
    Rejected,
}

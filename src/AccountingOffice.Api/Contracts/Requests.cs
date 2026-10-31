using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Api.Contracts;

public sealed record BootstrapOfficeRequest(
    string LegalName,
    string? TradeName,
    string TaxId,
    string OfficeEmail,
    string AdminEmail,
    string AdminName,
    string AdminPassword);

public sealed record LoginRequest(string Email, string Password, bool RememberMe);

public sealed record RegisterClientRequest(
    Guid? ResponsibleId,
    EntityType EntityType,
    string TaxId,
    string LegalName,
    string? TradeName,
    ServiceScope ServiceScope,
    string? Email,
    string? Phone,
    DateOnly StartOfService);

public sealed record AddClientContactRequest(
    string FullName,
    string Email,
    string? Phone,
    ClientContactRole Role);

public sealed record OpenServiceRequestRequest(
    ServiceRequestType Type,
    ServiceRequestPriority Priority,
    string Title,
    string Description);

public sealed record TriageServiceRequestRequest(
    ServiceRequestStatus Status,
    ServiceRequestPriority Priority,
    DateOnly? DueDate);

public sealed record AddServiceRequestCommentRequest(
    string Message,
    Guid? MentionedTeamMemberId = null);

public sealed record RequestServiceRequestApprovalRequest(string Message);

public sealed record LinkRequestDocumentRequest(ServiceRequestDocumentRole Role);

public sealed record DecideServiceRequestApprovalRequest(
    bool Approved,
    string? Message);


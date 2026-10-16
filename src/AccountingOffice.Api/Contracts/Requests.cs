using AccountingOffice.Domain.Clients;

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

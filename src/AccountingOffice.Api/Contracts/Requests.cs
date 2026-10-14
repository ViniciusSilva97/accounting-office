using AccountingOffice.Domain.Clients;

namespace AccountingOffice.Api.Contracts;

public sealed record BootstrapOfficeRequest(
    string LegalName,
    string? TradeName,
    string TaxId,
    string OfficeEmail,
    string AdminEmail,
    string AdminName);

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

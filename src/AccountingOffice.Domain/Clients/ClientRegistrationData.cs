namespace AccountingOffice.Domain.Clients;

public sealed record ClientRegistrationData(
    EntityType EntityType,
    string TaxId,
    string LegalName,
    string? TradeName,
    ServiceScope ServiceScope,
    string? Email,
    string? Phone,
    DateOnly StartOfService);


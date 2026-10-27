namespace AccountingOffice.Domain.Clients;

public sealed record ClientContactData(
    string FullName,
    string Email,
    string? Phone,
    ClientContactRole Role);


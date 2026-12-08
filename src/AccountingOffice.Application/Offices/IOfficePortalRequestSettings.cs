namespace AccountingOffice.Application.Offices;

public interface IOfficePortalRequestSettings
{
    Task<bool> ReadAsync(Guid actorId, CancellationToken cancellationToken);
    Task SetOpeningAsync(Guid actorId, bool enabled, CancellationToken cancellationToken);
}

using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public interface IFiscalChecklistSettings
{
    Task<FiscalChecklist> ReadAsync(Guid actorId, CancellationToken ct);

    Task UpdateAsync(Guid actorId, FiscalChecklist checklist, CancellationToken ct);
}

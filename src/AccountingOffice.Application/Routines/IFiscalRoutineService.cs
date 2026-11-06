using AccountingOffice.Domain.Routines;

namespace AccountingOffice.Application.Routines;

public interface IFiscalRoutineService
{
    Task<FiscalRoutine?> GetAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);

    Task StartAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct);

    Task CompleteAsync(Guid actorId, Guid clientId, DateOnly period, FiscalRoutineStep step, CancellationToken ct);
}

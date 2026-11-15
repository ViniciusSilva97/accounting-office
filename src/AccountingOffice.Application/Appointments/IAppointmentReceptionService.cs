namespace AccountingOffice.Application.Appointments;

public interface IAppointmentReceptionService
{
    Task ArriveAsync(Guid clientId, Guid contactId, Guid appointmentId, CancellationToken ct);
    Task AdmitAsync(Guid actorId, Guid appointmentId, CancellationToken ct);
    Task FinishAsync(Guid actorId, Guid appointmentId, CancellationToken ct);
}

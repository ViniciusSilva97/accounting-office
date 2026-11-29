using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;

namespace AccountingOffice.Api.Appointments;

public static class AppointmentPresentation
{
    public static string? AgendaPeriod(string? value) => value is "hoje" or "semana" ? value : null;

    public static string ReceptionLabel(AppointmentRow row) => row.ReceptionState switch
    {
        AppointmentReceptionState.TooEarly => "A recepção abre 10 minutos antes do horário",
        AppointmentReceptionState.Ready => "Recepção disponível",
        AppointmentReceptionState.Waiting => "Cliente na recepção, aguardando admissão",
        AppointmentReceptionState.InProgress => "Atendimento iniciado",
        AppointmentReceptionState.Finished => "Atendimento encerrado pelo responsável",
        AppointmentReceptionState.Expired => "Janela do atendimento encerrada",
        AppointmentReceptionState.Cancelled => "Recepção cancelada",
        _ => "A recepção depende da confirmação do horário",
    };

    // These are display hints. Services and domain methods revalidate each operation.
    public static bool CanEnterRoom(AppointmentRow row, DateTimeOffset now) =>
        row.ReceptionState == AppointmentReceptionState.InProgress && now >= row.StartsAt && now < row.EndsAt;

    public static bool CanArrive(AppointmentRow row, Guid contactId, DateTimeOffset now) =>
        row.Status == AppointmentStatus.Confirmed && row.RequestedById == contactId
        && row.ArrivedAt is null && row.FinishedAt is null
        && now >= row.StartsAt.AddMinutes(-Appointment.EarlyArrivalMinutes) && now < row.EndsAt;

    public static bool CanAdmit(AppointmentRow row, Guid actorId, DateTimeOffset now) =>
        row.Status == AppointmentStatus.Confirmed && row.AssigneeId == actorId
        && row.ArrivedAt is not null && row.AdmittedAt is null && row.FinishedAt is null
        && now >= row.StartsAt && now < row.EndsAt;

    public static bool CanFinish(AppointmentRow row, Guid actorId) =>
        row.Status == AppointmentStatus.Confirmed && row.AssigneeId == actorId
        && row.AdmittedAt is not null && row.FinishedAt is null;
}


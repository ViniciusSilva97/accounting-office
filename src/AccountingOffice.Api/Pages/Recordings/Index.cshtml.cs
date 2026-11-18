using AccountingOffice.Api.Security;
using AccountingOffice.Application.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Recordings;

[Authorize]
public sealed class IndexModel(IRecordingHistoryService history, RecordingHistorySession sessions) : PageModel
{
    public RecordingHistoryPage Overview { get; private set; } = new([], 0, false);
    public Guid? AppointmentId { get; private set; }
    public async Task OnGetAsync(Guid? appointmentId, int pageNumber, CancellationToken ct)
    {
        AppointmentId = appointmentId;
        Overview = await history.ReadAsync(await sessions.UserIdAsync(User), appointmentId, pageNumber, ct);
    }
    public static string StateLabel(string state) => state switch
    {
        "Ready" => "Disponível", "Pending" => "Aguardando processamento", "Processing" => "Validando gravação",
        "Failed" => "Falha no processamento", "Interrupted" => "Envio interrompido", "Capturing" => "Gravação em andamento",
        "Closing" => "Finalizando envio", "RemovalPending" => "Remoção solicitada — arquivos aguardando limpeza",
        "Removed" => "Arquivos removidos — histórico preservado", _ => "Aguardando validação",
    };
}

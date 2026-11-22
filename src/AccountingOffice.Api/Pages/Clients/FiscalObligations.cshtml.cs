using System.Globalization;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Routines;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FiscalObligationsModel(IFiscalObligationService obligations) : PageModel
{
    public FiscalObligationCalendar State { get; private set; } = null!;
    public bool PendingOnly { get; private set; }
    public FiscalResponsibility Responsibility { get; private set; }
    public async Task OnGetAsync(string? mes, Guid? cliente, bool pendentes = true,
        FiscalResponsibility responsabilidade = FiscalResponsibility.All, int pagina = 1, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) throw new DomainValidationException("Confira os filtros do calendário.");
        PendingOnly = pendentes; Responsibility = responsabilidade;
        State = await obligations.CalendarAsync(CurrentUser.TeamMemberId(User), string.IsNullOrEmpty(mes) ? null : ParseMonth(mes),
            cliente, pendentes, responsabilidade, pagina, ct);
    }
    internal static DateOnly ParseMonth(string? value)
    {
        if (value?.Length != 7 || !DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var date)) throw new DomainValidationException("Informe a competência no formato ano e mês.");
        return date;
    }
    public static string Status(FiscalObligationStatus status) => status switch
    { FiscalObligationStatus.Completed => "Concluída pelo escritório", FiscalObligationStatus.Cancelled => "Cancelada", _ => "Pendente" };
}

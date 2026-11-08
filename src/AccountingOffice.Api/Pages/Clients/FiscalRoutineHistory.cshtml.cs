using System.Globalization;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
public sealed class FiscalRoutineHistoryModel(IFiscalRoutineHistoryQuery query) : PageModel
{
    public Guid ClientId { get; private set; }
    public string Competencia { get; private set; } = string.Empty;
    public FiscalRoutineHistory History { get; private set; } = null!;

    public async Task OnGetAsync(Guid id, string? competencia, CancellationToken ct)
    {
        if (competencia?.Length != 7 || !DateOnly.TryParseExact(competencia + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var period))
            throw new DomainValidationException("Informe a competência no formato ano e mês.");

        ClientId = id;
        Competencia = period.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        History = await query.ReadAsync(CurrentUser.TeamMemberId(User), id, period, ct);
    }

    public string LocalTime(DateTimeOffset timestamp) => OfficeTimeZoneResolver.Format(timestamp, History.TimeZone);
}

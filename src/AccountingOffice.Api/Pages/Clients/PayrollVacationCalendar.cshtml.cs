using System.Globalization;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.ServiceRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollVacationCalendarModel(
    GetClientHandler getClient,
    IAdmissionEmploymentService admissionEmployment,
    OfficeTimeZoneResolver timeZoneResolver,
    IApplicationClock clock) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public string Period { get; private set; } = string.Empty;
    public IReadOnlyList<VacationCalendarEntry> Entries { get; private set; } = [];

    public async Task OnGetAsync(Guid id, string? periodo, CancellationToken cancellationToken)
    {
        var actorId = CurrentUser.TeamMemberId(User);
        Client = await getClient.HandleAsync(actorId, id, cancellationToken);

        if (string.IsNullOrEmpty(periodo))
        {
            var timezone = await timeZoneResolver.ResolveForClientAsync(id, cancellationToken);
            var localDate = TimeZoneInfo.ConvertTime(clock.UtcNow, timezone);
            periodo = localDate.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        }

        if (!DateOnly.TryParseExact($"{periodo}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var monthStart))
        {
            ModelState.AddModelError(string.Empty, "Informe um mês e um ano válidos.");
            return;
        }

        Period = periodo;
        var monthEnd = new DateOnly(monthStart.Year, monthStart.Month, DateTime.DaysInMonth(monthStart.Year, monthStart.Month));
        var workspace = await admissionEmployment.ReadAsync(actorId, id, cancellationToken);
        var vacations = await admissionEmployment.ListVacationsAsync(actorId, id, cancellationToken);
        Entries = (from vacation in vacations
                   where vacation.CancelledAt is null && vacation.StartDate <= monthEnd && vacation.EndDate >= monthStart
                   join employment in workspace.ByRequest.Values
                       on vacation.EmploymentRequestId equals employment.RequestId
                   orderby vacation.StartDate, employment.WorkerName, vacation.Id
                   select new VacationCalendarEntry(vacation, employment)).ToArray();
    }
}

public sealed record VacationCalendarEntry(PayrollVacationSnapshot Vacation, PayrollEmploymentSnapshot Employment);

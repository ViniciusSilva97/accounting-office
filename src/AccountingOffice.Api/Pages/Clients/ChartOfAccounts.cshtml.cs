using AccountingOffice.Application.Accounting;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "OfficeMember")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ChartOfAccountsModel(GetClientHandler getClient, IChartOfAccountsService accounts) : PageModel
{
    public ClientSnapshot Client { get; private set; } = null!;
    public IReadOnlyList<LedgerAccount> Accounts { get; private set; } = [];
    public bool CanChange => !User.IsInRole(TeamRole.Viewer.ToString());
    private Guid ActorId => CurrentUser.TeamMemberId(User);

    public async Task OnGetAsync(Guid id, CancellationToken ct)
    {
        Client = await getClient.HandleAsync(ActorId, id, ct);
        Accounts = await accounts.ListAsync(ActorId, id, ct);
    }

    public Task<IActionResult> OnPostCreateAsync(
        Guid id, string? code, string? name, LedgerAccountGroup? group, CancellationToken ct) =>
        WriteAsync(id, async () =>
        {
            if (group is null)
                throw new DomainValidationException("Selecione o grupo contábil da conta.");

            await accounts.CreateAsync(ActorId, id, code, name, group.Value, ct);
            return "Conta registrada.";
        }, ct);

    public Task<IActionResult> OnPostStarterAsync(Guid id, CancellationToken ct) =>
        WriteAsync(id, async () =>
        {
            var added = await accounts.AddStarterAccountsAsync(ActorId, id, ct);
            return added switch
            {
                0 => "As contas iniciais já estão no plano.",
                1 => "Uma conta inicial foi incluída.",
                _ => $"{added} contas iniciais incluídas.",
            };
        }, ct);

    public Task<IActionResult> OnPostSetActiveAsync(Guid id, string? code, bool? active, CancellationToken ct) =>
        WriteAsync(id, async () =>
        {
            if (active is null)
                throw new DomainValidationException("Informe a situação da conta.");
            await accounts.SetActiveAsync(ActorId, id, code, active.Value, ct);
            return active.Value ? "Conta ativada." : "Conta inativada.";
        }, ct);

    public static string GroupLabel(LedgerAccountGroup group) => group switch
    {
        LedgerAccountGroup.Asset => "Ativo",
        LedgerAccountGroup.Liability => "Passivo",
        LedgerAccountGroup.Equity => "Patrimônio líquido",
        LedgerAccountGroup.Revenue => "Receitas",
        LedgerAccountGroup.Expense => "Custos e despesas",
        _ => group.ToString(),
    };

    public string? TakeNotice() => TempData[$"ChartOfAccountsNotice:{Client.Id}"] as string;

    private async Task<IActionResult> WriteAsync(Guid id, Func<Task<string>> apply, CancellationToken ct)
    {
        try
        {
            if (!ModelState.IsValid)
                throw new DomainValidationException("Confira os dados da conta.");

            TempData[$"ChartOfAccountsNotice:{id}"] = await apply();
            return RedirectToPage(new { id });
        }
        catch (DomainException error) when (error is DomainValidationException or DomainConflictException)
        {
            ModelState.AddModelError(string.Empty, error.Message);
            await OnGetAsync(id, ct);
            return Page();
        }
    }
}

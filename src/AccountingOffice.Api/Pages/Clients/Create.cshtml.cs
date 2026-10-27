using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages.Clients;

[Authorize(Policy = "CanRegisterClients")]
public sealed class CreateModel(RegisterClientHandler handler) : PageModel
{
    [BindProperty]
    public ClientInput Input { get; set; } = new();

    public void OnGet()
    {
        Input.StartOfService = DateOnly.FromDateTime(DateTime.Today);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var client = await handler.HandleAsync(
                new RegisterClientCommand(
                    CurrentUser.TeamMemberId(User),
                    null,
                    Input.EntityType,
                    Input.TaxId,
                    Input.LegalName,
                    Input.TradeName,
                    Input.ServiceScope,
                    Input.Email,
                    Input.Phone,
                    Input.StartOfService),
                cancellationToken);
            return RedirectToPage("/Clients/Details", new { id = client.Id });
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }
    }

    public sealed class ClientInput
    {
        [Display(Name = "Tipo de pessoa")]
        public EntityType EntityType { get; set; } = EntityType.Company;

        [Required(ErrorMessage = "Informe o CPF ou CNPJ.")]
        [Display(Name = "CPF ou CNPJ")]
        public string TaxId { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe o nome ou razão social.")]
        [Display(Name = "Nome ou razão social")]
        public string LegalName { get; set; } = string.Empty;

        [Display(Name = "Nome fantasia")]
        public string? TradeName { get; set; }

        [Display(Name = "Atividade")]
        public ServiceScope ServiceScope { get; set; } = ServiceScope.Services;

        [Required(ErrorMessage = "Informe a data de início.")]
        [DataType(DataType.Date)]
        [Display(Name = "Início do atendimento")]
        public DateOnly StartOfService { get; set; }

        [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
        [Display(Name = "E-mail")]
        public string? Email { get; set; }

        [Display(Name = "Telefone")]
        public string? Phone { get; set; }
    }
}


using System.ComponentModel.DataAnnotations;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccountingOffice.Api.Pages;

[AllowAnonymous]
public sealed class SetupModel(
    BootstrapOfficeHandler handler,
    ITeamMemberRepository members) : PageModel
{
    [BindProperty]
    public SetupInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        return await members.AnyAsync(cancellationToken)
            ? LocalRedirect("/account/login")
            : Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await handler.HandleAsync(
                new BootstrapOfficeCommand(
                    Input.LegalName,
                    Input.TradeName,
                    Input.TaxId,
                    Input.OfficeEmail,
                    Input.AdminEmail,
                    Input.AdminName,
                    Input.AdminPassword),
                cancellationToken);
        }
        catch (DomainException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return Page();
        }

        TempData["Notice"] = "Escritório criado. Entre com a conta administrativa.";
        return LocalRedirect("/account/login");
    }

    public sealed class SetupInput
    {
        [Required(ErrorMessage = "Informe a razão social.")]
        [Display(Name = "Razão social")]
        public string LegalName { get; set; } = string.Empty;

        [Display(Name = "Nome fantasia")]
        public string? TradeName { get; set; }

        [Required(ErrorMessage = "Informe o CNPJ.")]
        [Display(Name = "CNPJ")]
        public string TaxId { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe o e-mail do escritório.")]
        [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
        [Display(Name = "E-mail do escritório")]
        public string OfficeEmail { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe o nome do administrador.")]
        [Display(Name = "Nome completo")]
        public string AdminName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe o e-mail do administrador.")]
        [EmailAddress(ErrorMessage = "Informe um e-mail válido.")]
        [Display(Name = "E-mail de acesso")]
        public string AdminEmail { get; set; } = string.Empty;

        [Required(ErrorMessage = "Informe a senha.")]
        [MinLength(10, ErrorMessage = "A senha deve ter pelo menos 10 caracteres.")]
        [DataType(DataType.Password)]
        [Display(Name = "Senha")]
        public string AdminPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirme a senha.")]
        [Compare(nameof(AdminPassword), ErrorMessage = "As senhas não conferem.")]
        [DataType(DataType.Password)]
        [Display(Name = "Confirmar senha")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}


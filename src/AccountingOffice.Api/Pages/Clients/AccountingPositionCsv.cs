using AccountingOffice.Application.Accounting;

namespace AccountingOffice.Api.Pages.Clients;

internal static class AccountingPositionCsv
{
    public static byte[] Create(string clientName, string period, AccountingPosition position)
    {
        var csv = new AccountingCsvWriter();
        csv.AppendRow("Cliente", "Competência", "Tipo", "Grupo", "Código", "Descrição", "Situação", "Saldo final (R$)");

        foreach (var group in position.GetGroups())
        {
            csv.AppendRowWithAmounts([clientName, period, "Grupo", group.Title, null, group.Title, null], group.Total);
            foreach (var account in group.Accounts)
                csv.AppendRowWithAmounts([clientName, period, "Conta", group.Title, account.Code, account.Name,
                    account.IsActive ? "Ativa" : "Inativa"], account.Balance);
        }

        foreach (var row in position.GetSummary())
            csv.AppendRowWithAmounts([clientName, period, "Resumo", null, null, row.Label, null], row.Balance);

        return csv.GetBytes();
    }
}

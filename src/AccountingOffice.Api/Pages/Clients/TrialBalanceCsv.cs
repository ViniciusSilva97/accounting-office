using AccountingOffice.Application.Accounting;
using AccountingOffice.Domain.Accounting;
using static AccountingOffice.Api.Pages.Clients.AccountingCsvWriter;

namespace AccountingOffice.Api.Pages.Clients;

internal static class TrialBalanceCsv
{
    public static byte[] Create(string clientName, string period, TrialBalanceOverview report)
    {
        var csv = new AccountingCsvWriter();
        csv.AppendRow("Cliente", "Competência", "Código", "Conta", "Grupo", "Situação",
            "Saldo anterior devedor (R$)", "Saldo anterior credor (R$)", "Débitos do mês (R$)",
            "Créditos do mês (R$)", "Saldo final devedor (R$)", "Saldo final credor (R$)");

        foreach (var account in report.Accounts)
        {
            csv.AppendRow(clientName, period, account.Code, account.Name,
                ChartOfAccountsModel.GroupLabel((LedgerAccountGroup)account.AccountGroup),
                account.IsActive ? "Ativa" : "Inativa",
                Amount(account.OpeningDebit), Amount(account.OpeningCredit), Amount(account.Debits),
                Amount(account.Credits), Amount(account.ClosingDebit), Amount(account.ClosingCredit));
        }

        csv.AppendRow(clientName, period, null, "Totais", null, null,
            Amount(report.OpeningDebits), Amount(report.OpeningCredits), Amount(report.Debits),
            Amount(report.Credits), Amount(report.ClosingDebits), Amount(report.ClosingCredits));
        return csv.GetBytes();
    }
}

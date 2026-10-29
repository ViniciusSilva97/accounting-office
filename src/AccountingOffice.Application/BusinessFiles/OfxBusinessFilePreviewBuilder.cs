using System.Globalization;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class OfxBusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const int MaximumRows = 200;

    public string Name => nameof(OfxBusinessFilePreviewBuilder);
    public string Version => "1.0.0";
    public int Priority => 80;

    public bool CanBuild(BusinessFileProbe probe) => OfxReader.LooksLikeOfx(probe.Prefix.Span);

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        var document = await OfxReader.ReadAsync(input.Content, cancellationToken);
        var duplicateFitIds = OfxReader.DuplicateFitIdCount(document);
        var creditTotal = document.Transactions
            .Where(transaction => transaction.Amount is > 0)
            .Sum(transaction => transaction.Amount ?? 0m);
        var debitTotal = document.Transactions
            .Where(transaction => transaction.Amount is < 0)
            .Sum(transaction => transaction.Amount ?? 0m);

        var sections = new List<BusinessFilePreviewSection>
        {
            new("Identificação do arquivo", CompactFields(
                new("Documento", "Open Financial Exchange — OFX", true),
                new("Versão", document.Header.Version, true),
                new("Sintaxe", document.Header.Syntax),
                new("Codificação declarada", document.Header.Encoding),
                new("Moeda", Display(document.Currency), true),
                new("Período", $"{OfxReader.FormatDate(document.InitialDate)} a {OfxReader.FormatDate(document.FinalDate)}"))),
            new("Conta declarada", CompactFields(
                new("Origem", document.Account.Kind, true),
                new("Banco", OfxReader.MaskIdentifier(document.Account.BankId)),
                new("Agência", OfxReader.MaskIdentifier(document.Account.BranchId)),
                new("Conta/cartão", OfxReader.MaskIdentifier(document.Account.AccountId), true),
                new("Tipo", Display(document.Account.AccountType)))),
            new("Resumo informativo", CompactFields(
                new("Transações", document.Transactions.Count.ToString("N0", CultureInfo.GetCultureInfo("pt-BR")), true),
                new("Créditos no arquivo", OfxReader.FormatMoney(creditTotal, document.Currency)),
                new("Débitos no arquivo", OfxReader.FormatMoney(debitTotal, document.Currency)),
                new("Saldo contábil declarado", OfxReader.FormatMoney(document.LedgerBalance, document.Currency), true),
                new("Saldo disponível declarado", OfxReader.FormatMoney(document.AvailableBalance, document.Currency)))),
            new("Conferências técnicas", CompactFields(
                new("FITID", duplicateFitIds == 0 ? "Sem repetição detectada" : $"{duplicateFitIds} repetição(ões)", true),
                new("Transações incompletas", document.InvalidTransactionCount.ToString(CultureInfo.InvariantCulture)),
                new("Estrutura", document.StructuralProblems.Count == 0 ? "Compatível na inspeção inicial" : "Com problemas"),
                new("Extratos no arquivo", document.StatementCount.ToString(CultureInfo.InvariantCulture)))),
        };

        var rows = document.Transactions
            .Take(MaximumRows)
            .Select(transaction => (IReadOnlyList<string>)[
                OfxReader.FormatDate(transaction.PostedAt),
                TransactionType(transaction.Type),
                Description(transaction),
                OfxReader.FormatMoney(transaction.Amount, document.Currency),
                OfxReader.MaskIdentifier(transaction.FitId),
                OfxReader.MaskIdentifier(transaction.CheckNumber)])
            .ToArray();
        var tables = rows.Length == 0
            ? Array.Empty<BusinessFilePreviewTable>()
            : new[]
            {
                new BusinessFilePreviewTable(
                    "Lançamentos do extrato",
                    ["Data", "Tipo", "Descrição declarada", "Valor", "FITID", "Documento/cheque"],
                    rows,
                    document.Transactions.Count > MaximumRows
                        ? $"Exibindo os primeiros {MaximumRows} de {document.Transactions.Count} lançamentos. Baixe o original para conferência completa."
                        : "Valores positivos e negativos seguem a perspectiva declarada no arquivo OFX."),
            };

        return new BusinessFilePreview(
            "OFX",
            "Extrato financeiro OFX",
            $"{document.Account.Kind} · {OfxReader.FormatDate(document.InitialDate)} a {OfxReader.FormatDate(document.FinalDate)}",
            Name,
            Version,
            sections,
            tables,
            "Esta visualização organiza dados declarados no OFX original. Ela não confirma o saldo na instituição, não substitui o extrato oficial, não realiza conciliação contábil, não classifica contas e não altera lançamentos.",
            "ofx");
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value != "Não informado").ToArray();

    private static string Display(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? "Não informado"
            : value.Trim().Length <= 200 ? value.Trim() : $"{value.Trim()[..200]}…";

    private static string Description(OfxTransaction transaction)
    {
        var values = new[] { transaction.Name, transaction.Memo }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var description = values.Length == 0 ? "Não informado" : string.Join(" — ", values);
        return description.Length <= 300 ? description : $"{description[..300]}…";
    }

    private static string TransactionType(string value) => value.ToUpperInvariant() switch
    {
        "CREDIT" => "Crédito",
        "DEBIT" => "Débito",
        "INT" => "Juros",
        "DIV" => "Dividendos",
        "FEE" => "Tarifa",
        "SRVCHG" => "Encargo",
        "DEP" => "Depósito",
        "ATM" => "Caixa eletrônico",
        "POS" => "Compra",
        "XFER" => "Transferência",
        "CHECK" => "Cheque",
        "PAYMENT" => "Pagamento",
        "CASH" => "Dinheiro",
        "DIRECTDEBIT" => "Débito direto",
        "DIRECTDEP" => "Crédito direto",
        "REPEATPMT" => "Pagamento recorrente",
        "OTHER" => "Outro",
        _ => Display(value),
    };
}

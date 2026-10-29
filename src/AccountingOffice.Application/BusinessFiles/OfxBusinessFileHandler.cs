using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class OfxBusinessFileHandler : IBusinessFileHandler
{
    public string Name => nameof(OfxBusinessFileHandler);
    public string Version => "1.0.0";
    public int Priority => 80;

    public bool CanHandle(BusinessFileProbe probe) => OfxReader.LooksLikeOfx(probe.Prefix.Span);

    public Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var version = OfxReader.DetectVersion(probe.Prefix.Span);
        var syntax = OfxReader.DetectSyntax(probe.Prefix.Span);
        return Task.FromResult(new BusinessFileDetection(
            "OFX",
            $"{version} ({syntax})",
            version == "não identificada" ? 0.90m : 0.99m,
            $"Cabeçalho e corpo OFX reconhecidos; versão {version}, sintaxe {syntax}."));
    }

    public async Task<BusinessFileAnalysisResult> AnalyzeAsync(
        BusinessFileAnalysisInput input,
        CancellationToken cancellationToken)
    {
        var document = await OfxReader.ReadAsync(input.Content, cancellationToken);
        var duplicateFitIds = OfxReader.DuplicateFitIdCount(document);
        var credits = document.Transactions.Count(transaction => transaction.Amount is > 0);
        var debits = document.Transactions.Count(transaction => transaction.Amount is < 0);
        var findings = new List<BusinessFileFindingData>
        {
            new(
                "OFX_FILE_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"OFX {document.Header.Version} em {document.Header.Syntax} identificado como {document.Account.Kind.ToLowerInvariant()}.",
                "/OFX"),
            new(
                "OFX_ACCOUNT_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Conta {OfxReader.MaskIdentifier(document.Account.AccountId)}; banco {OfxReader.MaskIdentifier(document.Account.BankId)}; tipo {Safe(document.Account.AccountType)}.",
                "/OFX/account"),
            new(
                "OFX_PERIOD_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Período declarado: {OfxReader.FormatDate(document.InitialDate)} a {OfxReader.FormatDate(document.FinalDate)}.",
                "/OFX/transactions/period"),
            new(
                "OFX_TRANSACTION_COUNTS",
                BusinessFileFindingSeverity.Information,
                $"Transações lançadas: {document.Transactions.Count}; créditos: {credits}; débitos: {debits}.",
                "/OFX/transactions"),
        };

        if (document.LedgerBalance is not null)
        {
            findings.Add(new BusinessFileFindingData(
                "OFX_BALANCE_DECLARED",
                BusinessFileFindingSeverity.Information,
                $"Saldo contábil declarado no arquivo: {OfxReader.FormatMoney(document.LedgerBalance, document.Currency)}, em {OfxReader.FormatDate(document.LedgerBalanceAt)}.",
                "/OFX/ledger-balance"));
        }

        findings.Add(new BusinessFileFindingData(
            duplicateFitIds == 0 ? "OFX_FITID_VALID" : "OFX_FITID_DUPLICATED",
            duplicateFitIds == 0
                ? BusinessFileFindingSeverity.Information
                : BusinessFileFindingSeverity.Error,
            duplicateFitIds == 0
                ? "Os identificadores FITID informados não se repetem dentro do extrato apresentado."
                : $"Foram encontradas {duplicateFitIds} repetição(ões) de FITID no extrato.",
            "/OFX/transactions/FITID",
            duplicateFitIds == 0
                ? null
                : "Não concilie automaticamente este arquivo; obtenha nova exportação e confira a origem."));

        var structuralProblems = document.StructuralProblems.Count + document.InvalidTransactionCount;
        findings.Add(new BusinessFileFindingData(
            structuralProblems == 0 ? "OFX_STRUCTURE_VALID" : "OFX_STRUCTURE_INVALID",
            structuralProblems == 0
                ? BusinessFileFindingSeverity.Information
                : BusinessFileFindingSeverity.Error,
            structuralProblems == 0
                ? "Estrutura mínima, datas, valores e identificadores são compatíveis com a inspeção inicial do OFX."
                : $"Foram encontrados {structuralProblems} problema(s) de estrutura ou transação obrigatória incompleta.",
            "/OFX",
            structuralProblems == 0
                ? null
                : "Preserve o original e solicite nova exportação à instituição financeira."));

        findings.Add(new BusinessFileFindingData(
            "OFX_INSPECTION_COMPLETED",
            BusinessFileFindingSeverity.Information,
            "Inspeção técnica concluída. O resultado não confirma o saldo no banco, não concilia a contabilidade, não altera transações e não substitui o extrato oficial.",
            "/OFX"));

        return new BusinessFileAnalysisResult(findings);
    }

    public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<BusinessFileGeneratedArtifact?>(null);

    private static string Safe(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? "não informado"
            : value.Trim().Length <= 80 ? value.Trim() : $"{value.Trim()[..80]}…";
}

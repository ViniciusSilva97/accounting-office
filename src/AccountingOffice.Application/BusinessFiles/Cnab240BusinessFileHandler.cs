using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class Cnab240BusinessFileHandler : IBusinessFileHandler
{
    public string Name => nameof(Cnab240BusinessFileHandler);
    public string Version => "1.2.0";
    public int Priority => 75;

    public bool CanHandle(BusinessFileProbe probe) =>
        Cnab240Reader.LooksLikeCnab240(probe.Prefix.Span);

    public Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var version = Cnab240Reader.DetectLayoutVersion(probe.Prefix.Span);
        return Task.FromResult(new BusinessFileDetection(
            "CNAB 240",
            version,
            version is "não identificado" or "não informado" ? 0.90m : 0.99m,
            $"Cabeçalho fixo de 240 posições reconhecido; versão do leiaute do arquivo {version}."));
    }

    public async Task<BusinessFileAnalysisResult> AnalyzeAsync(
        BusinessFileAnalysisInput input,
        CancellationToken cancellationToken)
    {
        var document = await Cnab240Reader.ReadAsync(input.Content, cancellationToken);
        var structureValid = document.StructuralProblems.Count == 0;
        var findings = new List<BusinessFileFindingData>
        {
            new(
                "CNAB240_FILE_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"CNAB 240 de {Cnab240Reader.Direction(document.Header.DirectionCode).ToLowerInvariant()} identificado; banco {Cnab240Reader.MaskIdentifier(document.Header.BankCode)}; leiaute {Safe(document.Header.LayoutVersion)}.",
                "/CNAB240/header"),
            new(
                "CNAB240_COMPANY_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Empresa {Safe(document.Header.CompanyName)}; inscrição {Cnab240Reader.MaskIdentifier(document.Header.CompanyRegistration)}; conta {Cnab240Reader.MaskIdentifier(document.Header.Account)}.",
                "/CNAB240/company"),
            new(
                "CNAB240_GENERATION_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Geração declarada: {Cnab240Reader.FormatDate(document.Header.CreatedOn)} às {Cnab240Reader.FormatTime(document.Header.CreatedAt)}; sequência {Cnab240Reader.MaskIdentifier(document.Header.Sequence)}.",
                "/CNAB240/generation"),
            new(
                "CNAB240_RECORD_COUNTS",
                BusinessFileFindingSeverity.Information,
                $"Lotes encontrados: {document.Batches.Count}; detalhes: {document.Details.Count}; registros: {document.ActualRecordCount}.",
                "/CNAB240/records"),
            new(
                structureValid ? "CNAB240_STRUCTURE_VALID" : "CNAB240_STRUCTURE_INVALID",
                structureValid
                    ? BusinessFileFindingSeverity.Information
                    : BusinessFileFindingSeverity.Error,
                structureValid
                    ? "Cabeçalho, lotes, sequências e trailers são compatíveis com a inspeção estrutural inicial do CNAB 240."
                    : $"Foram encontrados {document.StructuralProblems.Count} problema(s) na estrutura, sequência ou contagem do CNAB 240.",
                "/CNAB240",
                structureValid
                    ? null
                    : "Preserve o original, não transmita nem processe automaticamente e solicite nova exportação ao banco ou sistema de origem."),
        };

        if (!document.UsesCrLf)
        {
            findings.Add(new BusinessFileFindingData(
                "CNAB240_LINE_ENDING_WARNING",
                BusinessFileFindingSeverity.Warning,
                "O arquivo não utiliza terminação CRLF em seus registros.",
                "/CNAB240/records",
                "Confirme no manual e no canal do banco se a terminação utilizada é aceita antes de transmitir."));
        }

        if (document.CollectionReturns.Count > 0)
        {
            var completePairs = document.CollectionReturns.Count(item => item.HasSegmentU);
            findings.Add(new BusinessFileFindingData(
                "CNAB240_COLLECTION_RETURN_COUNTS",
                completePairs == document.CollectionReturns.Count
                    ? BusinessFileFindingSeverity.Information
                    : BusinessFileFindingSeverity.Error,
                $"Retorno de cobrança: {document.CollectionReturns.Count} título(s), com {completePairs} par(es) T/U completo(s).",
                "/CNAB240/collection-return"));
            findings.Add(new BusinessFileFindingData(
                "CNAB240_COLLECTION_RETURN_VALUES",
                BusinessFileFindingSeverity.Information,
                $"Valores declarados nos segmentos T/U: nominal {Cnab240Reader.FormatMoney(document.CollectionReturns.Sum(item => item.NominalValue ?? 0m))}; pago {Cnab240Reader.FormatMoney(document.CollectionReturns.Sum(item => item.PaidAmount ?? 0m))}; líquido {Cnab240Reader.FormatMoney(document.CollectionReturns.Sum(item => item.NetAmount ?? 0m))}.",
                "/CNAB240/collection-return/values"));
        }

        if (document.CollectionRemittances.Count > 0)
        {
            var completePairs = document.CollectionRemittances.Count(item => item.HasSegmentQ);
            var requiredPairs = document.CollectionRemittances.Count(item => item.RequiresSegmentQ);
            findings.Add(new BusinessFileFindingData(
                "CNAB240_COLLECTION_REMITTANCE_COUNTS",
                document.CollectionRemittances.All(item => !item.RequiresSegmentQ || item.HasSegmentQ)
                    ? BusinessFileFindingSeverity.Information
                    : BusinessFileFindingSeverity.Error,
                $"Remessa de cobrança: {document.CollectionRemittances.Count} título(s); {completePairs} par(es) P/Q; {requiredPairs} entrada(s) exige(m) Q.",
                "/CNAB240/collection-remittance"));
            findings.Add(new BusinessFileFindingData(
                "CNAB240_COLLECTION_REMITTANCE_VALUES",
                BusinessFileFindingSeverity.Information,
                $"Valor nominal total declarado nos segmentos P: {Cnab240Reader.FormatMoney(document.CollectionRemittances.Sum(item => item.NominalValue ?? 0m))}.",
                "/CNAB240/collection-remittance/values"));
        }

        findings.Add(new BusinessFileFindingData(
            "CNAB240_INSPECTION_COMPLETED",
            BusinessFileFindingSeverity.Information,
            "Inspeção técnica concluída. O resultado não transmite o arquivo, não confirma aceite, liquidação ou saldo, não interpreta regras particulares do banco e não substitui o retorno bancário.",
            "/CNAB240"));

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

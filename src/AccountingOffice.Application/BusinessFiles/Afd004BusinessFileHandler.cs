using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class Afd004BusinessFileHandler : IBusinessFileHandler
{
    public string Name => nameof(Afd004BusinessFileHandler);
    public string Version => "1.0.0";
    public int Priority => 90;

    public bool CanHandle(BusinessFileProbe probe) =>
        Afd004Reader.LooksLikeAfd(probe.Prefix.Span);

    public Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var version = Afd004Reader.DetectLayoutVersion(probe.Prefix.Span);
        var supported = string.Equals(version, "004", StringComparison.Ordinal);
        return Task.FromResult(new BusinessFileDetection(
            supported ? "AFD" : "AFD (leiaute não suportado)",
            version,
            supported ? 0.99m : 0.90m,
            supported
                ? "Cabeçalho fixo e versão 004 do Arquivo Fonte de Dados reconhecidos."
                : $"Estrutura de AFD reconhecida, mas o leiaute {version} não é suportado por este adaptador."));
    }

    public async Task<BusinessFileAnalysisResult> AnalyzeAsync(
        BusinessFileAnalysisInput input,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(input.Detection.LayoutVersion, "004", StringComparison.Ordinal))
        {
            return new BusinessFileAnalysisResult(
                [new BusinessFileFindingData(
                    "AFD_LAYOUT_UNSUPPORTED",
                    BusinessFileFindingSeverity.Error,
                    $"O leiaute {input.Detection.LayoutVersion} foi reconhecido, mas esta versão suporta somente o AFD 004.",
                    "/AFD/header/layout",
                    "Exporte o AFD no leiaute vigente ou aguarde um adaptador específico para a versão informada.")]);
        }

        var document = await Afd004Reader.ReadAsync(input.Content, cancellationToken);
        var findings = new List<BusinessFileFindingData>
        {
            new(
                "AFD_FILE_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"AFD 004 identificado para {SafeDisplay(document.Header.EmployerName)}; empregador {Afd004Reader.MaskIdentifier(document.Header.EmployerTaxId)}.",
                "/AFD/header"),
            new(
                "AFD_PERIOD_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Período declarado: {Afd004Reader.FormatDate(document.Header.InitialDate)} a {Afd004Reader.FormatDate(document.Header.FinalDate)}; geração {Afd004Reader.FormatDateTime(document.Header.GeneratedAt)}.",
                "/AFD/header/period"),
        };

        var counts = Enumerable.Range(2, 6)
            .Select(value => (char)('0' + value))
            .ToDictionary(type => type, type => document.Records.Count(record => record.Type == type));
        findings.Add(new BusinessFileFindingData(
            "AFD_RECORD_COUNTS",
            BusinessFileFindingSeverity.Information,
            $"Registros lidos: marcações REP-C/REP-A {counts['3']}; marcações REP-P {counts['7']}; empregados {counts['5']}; eventos sensíveis {counts['6']}.",
            "/AFD/records"));

        AddBooleanFinding(
            findings,
            Afd004Reader.HasStrictNsrOrder(document),
            "AFD_NSR_ORDER_VALID",
            "AFD_NSR_ORDER_INVALID",
            "Os registros estão em ordem crescente de NSR.",
            "Os registros não estão em ordem crescente de NSR.",
            "/AFD/records/nsr",
            "Exporte novamente o arquivo pelo REP e preserve o original para conferência.");

        var crcRecords = document.Records.Where(record => record.CrcValid is not null).ToArray();
        var invalidCrc = crcRecords.Count(record => record.CrcValid == false)
            + (document.Header.CrcValid ? 0 : 1);
        AddBooleanFinding(
            findings,
            invalidCrc == 0,
            "AFD_CRC_VALID",
            "AFD_CRC_INVALID",
            $"CRC-16/KERMIT compatível no cabeçalho e em {crcRecords.Length} registro(s) aplicável(is).",
            $"Foram encontrados {invalidCrc} registro(s) com CRC-16 incompatível.",
            "/AFD/records/crc",
            "Não altere o arquivo; obtenha nova exportação do REP e investigue a integridade da origem.");

        AddBooleanFinding(
            findings,
            Afd004Reader.TrailerMatches(document),
            "AFD_TRAILER_VALID",
            "AFD_TRAILER_INVALID",
            "As quantidades informadas no trailer correspondem aos registros lidos.",
            document.Trailer is null
                ? "O trailer obrigatório não foi localizado."
                : "As quantidades do trailer divergem dos registros lidos.",
            "/AFD/trailer",
            "Exporte novamente o AFD e confira se o arquivo foi transmitido por completo.");

        if (document.SignaturePresent)
        {
            findings.Add(new BusinessFileFindingData(
                "AFD_SIGNATURE_DECLARED",
                BusinessFileFindingSeverity.Information,
                document.DetachedSignatureDeclared
                    ? "O AFD declara assinatura destacada em arquivo P7S. A assinatura não foi validada nesta versão."
                    : "O AFD contém o registro de assinatura. A assinatura não foi validada nesta versão.",
                "/AFD/signature"));
        }
        else
        {
            findings.Add(new BusinessFileFindingData(
                "AFD_SIGNATURE_MISSING",
                BusinessFileFindingSeverity.Warning,
                "O registro de assinatura digital não foi localizado após o trailer.",
                "/AFD/signature",
                "Confirme se a exportação inclui a assinatura e, para REP-A/REP-P, o arquivo P7S correspondente."));
        }

        var structuralProblems = document.BlankLineCount
            + document.UnknownRecordCount
            + document.InvalidLengthCount
            + document.InvalidHashCount;
        findings.Add(new BusinessFileFindingData(
            structuralProblems == 0 ? "AFD_STRUCTURE_VALID" : "AFD_STRUCTURE_INVALID",
            structuralProblems == 0
                ? BusinessFileFindingSeverity.Information
                : BusinessFileFindingSeverity.Error,
            structuralProblems == 0
                ? "Estrutura fixa, terminações de linha e hashes declarados são compatíveis com a inspeção inicial do AFD 004."
                : $"A inspeção encontrou {structuralProblems} problema(s) de estrutura, linha ou hash.",
            "/AFD",
            structuralProblems == 0
                ? null
                : "Preserve o original e solicite nova exportação ao sistema de ponto."));

        if (!document.UsesCrLf)
        {
            findings.Add(new BusinessFileFindingData(
                "AFD_LINE_ENDING_INVALID",
                BusinessFileFindingSeverity.Warning,
                "O arquivo não usa exclusivamente a terminação CRLF prevista no leiaute.",
                "/AFD/lines",
                "Evite editar o AFD em programas que convertam terminações de linha."));
        }

        findings.Add(new BusinessFileFindingData(
            "AFD_INSPECTION_COMPLETED",
            BusinessFileFindingSeverity.Information,
            "Inspeção técnica concluída. O resultado não valida a assinatura CAdES, não gera AEJ, não altera marcações e não conclui regularidade trabalhista.",
            "/AFD"));

        return new BusinessFileAnalysisResult(findings);
    }

    public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<BusinessFileGeneratedArtifact?>(null);

    private static void AddBooleanFinding(
        ICollection<BusinessFileFindingData> findings,
        bool valid,
        string validCode,
        string invalidCode,
        string validMessage,
        string invalidMessage,
        string location,
        string guidance) =>
        findings.Add(new BusinessFileFindingData(
            valid ? validCode : invalidCode,
            valid ? BusinessFileFindingSeverity.Information : BusinessFileFindingSeverity.Error,
            valid ? validMessage : invalidMessage,
            location,
            valid ? null : guidance));

    private static string SafeDisplay(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "empregador não informado";
        }

        var normalized = string.Join(' ', value.Split(
            [' ', '\t', '\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= 120 ? normalized : $"{normalized[..120]}…";
    }
}

using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class Aej002BusinessFileHandler : IBusinessFileHandler
{
    public string Name => nameof(Aej002BusinessFileHandler);
    public string Version => "1.0.0";
    public int Priority => 95;

    public bool CanHandle(BusinessFileProbe probe) =>
        Aej002Reader.LooksLikeAej(probe.Prefix.Span);

    public Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var version = Aej002Reader.DetectLayoutVersion(probe.Prefix.Span);
        var supported = string.Equals(version, "002", StringComparison.Ordinal);
        return Task.FromResult(new BusinessFileDetection(
            supported ? "AEJ" : "AEJ (leiaute não suportado)",
            version,
            supported ? 0.99m : 0.92m,
            supported
                ? "Cabeçalho delimitado e versão 002 do Arquivo Eletrônico de Jornada reconhecidos."
                : $"Estrutura de AEJ reconhecida, mas o leiaute {version} não é suportado por este adaptador."));
    }

    public async Task<BusinessFileAnalysisResult> AnalyzeAsync(
        BusinessFileAnalysisInput input,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(input.Detection.LayoutVersion, "002", StringComparison.Ordinal))
        {
            return new BusinessFileAnalysisResult(
                [new BusinessFileFindingData(
                    "AEJ_LAYOUT_UNSUPPORTED",
                    BusinessFileFindingSeverity.Error,
                    $"O leiaute {input.Detection.LayoutVersion} foi reconhecido, mas esta versão suporta somente o AEJ 002.",
                    "/AEJ/header/layout",
                    "Exporte o AEJ no leiaute vigente ou use um adaptador específico para a versão informada.")]);
        }

        var document = await Aej002Reader.ReadAsync(input.Content, cancellationToken);
        var findings = new List<BusinessFileFindingData>
        {
            new(
                "AEJ_FILE_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"AEJ 002 identificado para {SafeDisplay(document.Header.EmployerName)}; empregador {Aej002Reader.MaskIdentifier(document.Header.EmployerTaxId)}.",
                "/AEJ/header"),
            new(
                "AEJ_PERIOD_IDENTIFIED",
                BusinessFileFindingSeverity.Information,
                $"Período declarado: {Aej002Reader.FormatDate(document.Header.InitialDate)} a {Aej002Reader.FormatDate(document.Header.FinalDate)}; geração {Aej002Reader.FormatDateTime(document.Header.GeneratedAt)}.",
                "/AEJ/header/period"),
            new(
                "AEJ_RECORD_COUNTS",
                BusinessFileFindingSeverity.Information,
                $"Registros lidos: {document.Employees.Count} vínculo(s), {document.Schedules.Count} horário(s), {document.Punches.Count} marcação(ões) e {document.Absences.Count} ausência(s) ou movimento(s) de banco de horas.",
                "/AEJ/records"),
        };

        AddBooleanFinding(
            findings,
            Aej002Reader.TrailerMatches(document),
            "AEJ_TRAILER_VALID",
            "AEJ_TRAILER_INVALID",
            "As quantidades informadas no trailer correspondem aos registros lidos.",
            document.Trailer is null
                ? "O trailer obrigatório não foi localizado."
                : "As quantidades do trailer divergem dos registros lidos.",
            "/AEJ/trailer",
            "Preserve o original, exporte novamente o AEJ e confira se a transmissão foi concluída.");

        var referenceProblems = Aej002Reader.ReferenceProblems(document);
        AddBooleanFinding(
            findings,
            referenceProblems.Count == 0,
            "AEJ_REFERENCES_VALID",
            "AEJ_REFERENCES_INVALID",
            "As referências entre vínculos, REPs, horários, marcações e eventos são coerentes.",
            $"Foram encontradas {referenceProblems.Count} inconsistência(s) entre os registros relacionados.",
            "/AEJ/references",
            "Revise a exportação no PTRP sem inserir, remover ou alterar marcações no arquivo original.");

        var sensitivePunches = document.Punches.Count(punch => punch.Type == "D" || punch.Source is "I" or "P" or "X");
        findings.Add(new BusinessFileFindingData(
            "AEJ_SENSITIVE_MARKINGS_SUMMARY",
            sensitivePunches == 0
                ? BusinessFileFindingSeverity.Information
                : BusinessFileFindingSeverity.Warning,
            sensitivePunches == 0
                ? "Não foram identificadas marcações incluídas, desconsideradas, pré-assinaladas ou por exceção."
                : $"O arquivo contém {sensitivePunches} marcação(ões) incluída(s), desconsiderada(s), pré-assinalada(s) ou por exceção; confira os motivos e a realidade da jornada.",
            "/AEJ/records/05",
            sensitivePunches == 0
                ? null
                : "Use a visualização para conferência humana e preserve o AFD e demais evidências de origem."));

        if (document.SignaturePresent)
        {
            findings.Add(new BusinessFileFindingData(
                document.DetachedSignatureDeclared ? "AEJ_SIGNATURE_DECLARED" : "AEJ_SIGNATURE_INVALID",
                document.DetachedSignatureDeclared
                    ? BusinessFileFindingSeverity.Information
                    : BusinessFileFindingSeverity.Warning,
                document.DetachedSignatureDeclared
                    ? "O AEJ declara assinatura destacada em arquivo P7S. A assinatura não foi validada nesta versão."
                    : "Há conteúdo após o trailer, mas o marcador padronizado da assinatura P7S não foi confirmado.",
                "/AEJ/signature",
                document.DetachedSignatureDeclared
                    ? null
                    : "Confira a exportação e o arquivo P7S destacado correspondente."));
        }
        else
        {
            findings.Add(new BusinessFileFindingData(
                "AEJ_SIGNATURE_MISSING",
                BusinessFileFindingSeverity.Warning,
                "O registro de assinatura digital não foi localizado após o trailer.",
                "/AEJ/signature",
                "Confirme se a exportação inclui o marcador e o arquivo P7S destacado correspondente."));
        }

        var structuralProblems = document.BlankLineCount
            + Math.Max(document.InvalidRecordCount, document.StructuralProblems.Count);
        findings.Add(new BusinessFileFindingData(
            structuralProblems == 0 ? "AEJ_STRUCTURE_VALID" : "AEJ_STRUCTURE_INVALID",
            structuralProblems == 0
                ? BusinessFileFindingSeverity.Information
                : BusinessFileFindingSeverity.Error,
            structuralProblems == 0
                ? "Estrutura delimitada, campos e registros são compatíveis com a inspeção inicial do AEJ 002."
                : $"A inspeção encontrou {structuralProblems} problema(s) de estrutura ou conteúdo de campo.",
            "/AEJ",
            structuralProblems == 0
                ? null
                : "Preserve o original e solicite nova exportação ao programa de tratamento de ponto."));

        if (!document.UsesCrLf)
        {
            findings.Add(new BusinessFileFindingData(
                "AEJ_LINE_ENDING_INVALID",
                BusinessFileFindingSeverity.Warning,
                "O arquivo não usa exclusivamente a terminação CRLF prevista no leiaute.",
                "/AEJ/lines",
                "Evite editar o AEJ em programas que convertam terminações de linha."));
        }

        findings.Add(new BusinessFileFindingData(
            "AEJ_INSPECTION_COMPLETED",
            BusinessFileFindingSeverity.Information,
            "Inspeção técnica concluída. O resultado não valida a assinatura CAdES, não calcula jornada ou folha, não altera marcações e não conclui regularidade trabalhista.",
            "/AEJ"));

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

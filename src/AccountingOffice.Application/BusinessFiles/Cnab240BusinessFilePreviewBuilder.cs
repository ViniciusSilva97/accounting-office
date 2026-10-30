using System.Globalization;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class Cnab240BusinessFilePreviewBuilder : IBusinessFilePreviewBuilder
{
    private const int MaximumRows = 200;

    public string Name => nameof(Cnab240BusinessFilePreviewBuilder);
    public string Version => "1.1.0";
    public int Priority => 75;

    public bool CanBuild(BusinessFileProbe probe) =>
        Cnab240Reader.LooksLikeCnab240(probe.Prefix.Span);

    public async Task<BusinessFilePreview> BuildAsync(
        BusinessFilePreviewInput input,
        CancellationToken cancellationToken)
    {
        var document = await Cnab240Reader.ReadAsync(input.Content, cancellationToken);
        var sections = new List<BusinessFilePreviewSection>
        {
            new("Identificação do arquivo", CompactFields(
                new("Documento", "Padrão FEBRABAN CNAB 240", true),
                new("Fluxo declarado", Cnab240Reader.Direction(document.Header.DirectionCode), true),
                new("Leiaute do arquivo", Display(document.Header.LayoutVersion)),
                new("Banco", Cnab240Reader.MaskIdentifier(document.Header.BankCode)),
                new("Nome do banco", Display(document.Header.BankName)))),
            new("Empresa e conta declaradas", CompactFields(
                new("Empresa", Display(document.Header.CompanyName), true),
                new("Inscrição", Cnab240Reader.MaskIdentifier(document.Header.CompanyRegistration)),
                new("Convênio", Cnab240Reader.MaskIdentifier(document.Header.Agreement)),
                new("Agência", Cnab240Reader.MaskIdentifier(document.Header.Agency)),
                new("Conta", Cnab240Reader.MaskIdentifier(document.Header.Account), true))),
            new("Geração declarada", CompactFields(
                new("Data", Cnab240Reader.FormatDate(document.Header.CreatedOn), true),
                new("Hora", Cnab240Reader.FormatTime(document.Header.CreatedAt)),
                new("Sequência", Cnab240Reader.MaskIdentifier(document.Header.Sequence)),
                new("Terminação das linhas", document.UsesCrLf ? "CRLF" : "Diferente de CRLF"))),
            new("Conferência estrutural", CompactFields(
                new("Lotes", document.Batches.Count.ToString("N0", CultureInfo.GetCultureInfo("pt-BR")), true),
                new("Detalhes", document.Details.Count.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))),
                new("Registros", document.ActualRecordCount.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))),
                new("Contagem declarada", document.DeclaredRecordCount == document.ActualRecordCount ? "Confere" : "Não confere", true),
                new("Estrutura", document.StructuralProblems.Count == 0 ? "Compatível na inspeção inicial" : "Com problemas"))),
        };
        if (document.CollectionReturns.Count > 0)
        {
            sections.Add(new BusinessFilePreviewSection(
                "Retorno de cobrança — segmentos T/U",
                CompactFields(
                    new("Títulos", document.CollectionReturns.Count.ToString("N0", CultureInfo.GetCultureInfo("pt-BR")), true),
                    new("Pares T/U completos", document.CollectionReturns.Count(item => item.HasSegmentU).ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))),
                    new("Valor nominal declarado", Cnab240Reader.FormatMoney(document.CollectionReturns.Sum(item => item.NominalValue ?? 0m))),
                    new("Valor pago declarado", Cnab240Reader.FormatMoney(document.CollectionReturns.Sum(item => item.PaidAmount ?? 0m)), true),
                    new("Valor líquido declarado", Cnab240Reader.FormatMoney(document.CollectionReturns.Sum(item => item.NetAmount ?? 0m))))));
        }

        var batchRows = document.Batches
            .Select(batch => (IReadOnlyList<string>)[
                Display(batch.Number),
                Cnab240Reader.Operation(batch.OperationCode),
                batch.ServiceCode.Length == 0 ? "Não informado" : $"Código {batch.ServiceCode}",
                Display(batch.LayoutVersion),
                batch.DetailCount.ToString(CultureInfo.InvariantCulture),
                batch.DeclaredRecordCount < 0 ? "Inválida" : batch.DeclaredRecordCount.ToString(CultureInfo.InvariantCulture),
                batch.ActualRecordCount < 0 ? "Sem trailer" : batch.ActualRecordCount.ToString(CultureInfo.InvariantCulture)])
            .ToArray();
        var detailRows = document.Details
            .Take(MaximumRows)
            .Select(detail => (IReadOnlyList<string>)[
                detail.LineNumber.ToString(CultureInfo.InvariantCulture),
                Display(detail.BatchNumber),
                Display(detail.Sequence),
                Display(detail.Segment),
                Display(detail.MovementCode)])
            .ToArray();
        var tables = new List<BusinessFilePreviewTable>();
        if (batchRows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Lotes do arquivo",
                ["Lote", "Operação", "Serviço", "Leiaute", "Detalhes", "Registros declarados", "Registros encontrados"],
                batchRows,
                "Os códigos de serviço podem receber regras complementares do banco; esta versão não presume o significado operacional específico."));
        }

        if (detailRows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Registros de detalhe",
                ["Linha", "Lote", "Sequência", "Segmento", "Movimento"],
                detailRows,
                document.Details.Count > MaximumRows
                    ? $"Exibindo os primeiros {MaximumRows} de {document.Details.Count} detalhes. Baixe o original para conferência completa."
                    : "A tabela apresenta os campos estruturais comuns. Somente pares T/U de retorno de cobrança recebem detalhamento adicional nesta versão."));
        }

        var collectionRows = document.CollectionReturns
            .Take(MaximumRows)
            .Select(item => (IReadOnlyList<string>)[
                Cnab240Reader.ReturnMovement(item.MovementCode),
                Cnab240Reader.MaskIdentifier(item.DocumentNumber),
                Cnab240Reader.MaskIdentifier(item.OurNumber),
                Cnab240Reader.FormatDate(item.DueDate),
                Cnab240Reader.FormatMoney(item.NominalValue),
                Cnab240Reader.FormatMoney(item.PaidAmount),
                Cnab240Reader.FormatMoney(item.NetAmount),
                Cnab240Reader.FormatDate(item.OccurredOn),
                Cnab240Reader.FormatDate(item.CreditedOn),
                Payer(item)])
            .ToArray();
        if (collectionRows.Length > 0)
        {
            tables.Add(new BusinessFilePreviewTable(
                "Títulos do retorno de cobrança",
                ["Movimento", "Documento", "Nosso número", "Vencimento", "Valor nominal", "Valor pago", "Valor líquido", "Ocorrência", "Crédito", "Pagador"],
                collectionRows,
                document.CollectionReturns.Count > MaximumRows
                    ? $"Exibindo os primeiros {MaximumRows} de {document.CollectionReturns.Count} títulos. Baixe o original para conferência completa."
                    : "Valores, datas e movimento são os declarados pelos segmentos T/U. A tela não comprova liquidação ou crédito em conta."));
        }

        return new BusinessFilePreview(
            "CNAB 240",
            "Arquivo bancário CNAB 240",
            $"{Cnab240Reader.Direction(document.Header.DirectionCode)} · {document.Batches.Count} lote(s) · {document.Details.Count} detalhe(s)",
            Name,
            Version,
            sections,
            tables,
            "Esta visualização organiza campos comuns e retornos de cobrança T/U declarados no arquivo original. Ela não transmite o CNAB, não confirma aceite, liquidação, crédito ou saldo, não interpreta regras particulares do banco e não substitui a conferência no canal oficial da instituição.",
            "cnab240");
    }

    private static IReadOnlyList<BusinessFilePreviewField> CompactFields(
        params BusinessFilePreviewField[] fields) =>
        fields.Where(field => field.Value != "Não informado" && field.Value != "Não informada").ToArray();

    private static string Display(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? "Não informado"
            : value.Trim().Length <= 120 ? value.Trim() : $"{value.Trim()[..120]}…";

    private static string Payer(Cnab240CollectionReturn item)
    {
        var name = Display(item.PayerName);
        var registration = Cnab240Reader.MaskIdentifier(item.PayerRegistration);
        return name == "Não informado" ? registration : $"{name} · {registration}";
    }
}

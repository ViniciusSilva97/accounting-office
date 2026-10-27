using System.Text;
using System.Xml;
using System.Xml.Linq;
using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class GenericXmlBusinessFileHandler : IBusinessFileHandler
{
    private const long MaximumXmlCharacters = 5_000_000;

    public string Name => nameof(GenericXmlBusinessFileHandler);
    public string Version => "1.0.0";
    public int Priority => 10;

    public bool CanHandle(BusinessFileProbe probe)
    {
        var prefix = Encoding.UTF8.GetString(probe.Prefix.Span)
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.StartsWith('<');
    }

    public async Task<BusinessFileDetection> DetectAsync(
        BusinessFileProbe probe,
        CancellationToken cancellationToken)
    {
        await using var content = new MemoryStream(probe.Prefix.ToArray());
        using var reader = CreateReader(content);
        while (await reader.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            var version = reader.GetAttribute("versao")
                ?? reader.GetAttribute("version")
                ?? "não informada";
            return new BusinessFileDetection(
                $"XML:{reader.LocalName}",
                version,
                0.70m,
                "Documento XML reconhecido pela estrutura e pelo elemento raiz.");
        }

        throw new XmlException("O XML não possui elemento raiz.");
    }

    public async Task<BusinessFileAnalysisResult> AnalyzeAsync(
        BusinessFileAnalysisInput input,
        CancellationToken cancellationToken)
    {
        if (input.Content.CanSeek)
        {
            input.Content.Position = 0;
        }

        using var reader = CreateReader(input.Content);
        var document = await XDocument.LoadAsync(
            reader,
            LoadOptions.SetLineInfo,
            cancellationToken);
        var root = document.Root
            ?? throw new XmlException("O XML não possui elemento raiz.");
        var namespaceName = string.IsNullOrWhiteSpace(root.Name.NamespaceName)
            ? "sem namespace"
            : root.Name.NamespaceName;
        return new BusinessFileAnalysisResult(
            [
                new BusinessFileFindingData(
                    "XML_STRUCTURE_VALID",
                    BusinessFileFindingSeverity.Information,
                    $"Estrutura XML válida. Raiz: {root.Name.LocalName}; namespace: {namespaceName}.",
                    $"/{root.Name.LocalName}"),
            ]);
    }

    public Task<BusinessFileGeneratedArtifact?> GenerateAsync(
        BusinessFileGenerationRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult<BusinessFileGeneratedArtifact?>(null);

    private static XmlReader CreateReader(Stream content) =>
        XmlReader.Create(
            content,
            new XmlReaderSettings
            {
                Async = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumXmlCharacters,
                IgnoreComments = true,
            });
}


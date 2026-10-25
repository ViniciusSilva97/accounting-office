using System.Net;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace AccountingOffice.Application.BusinessFiles;

public sealed record XmlSchemaValidationResult(
    int ErrorCount,
    int WarningCount,
    int? FirstLine,
    int? FirstPosition)
{
    public bool IsValid => ErrorCount == 0;
}

public sealed class NFeXmlSchemaValidator
{
    public const string PackageVersion = "PL_010f_v1.04";
    public const string SchemaVersion = "4.00";
    private const string NamespaceUri = "http://www.portalfiscal.inf.br/nfe";
    private const string RootSchemaFile = "nfe_v4.00.xsd";
    private const string ResourcePrefix =
        "AccountingOffice.Application.BusinessFiles.Schemas.NFe.PL_010f_v1.04.";
    private static readonly string[] SchemaFiles =
    [
        "DFeTiposBasicos_v1.00.xsd",
        "leiauteNFe_v4.00.xsd",
        RootSchemaFile,
        "tiposBasico_v4.00.xsd",
        "xmldsig-core-schema_v1.01.xsd",
    ];
    private static readonly Lazy<NFeXmlSchemaValidator> DefaultInstance =
        new(() => new NFeXmlSchemaValidator(), LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly XmlSchemaSet _schemas;
    private readonly XmlSchemaElement _rootElement;

    public static NFeXmlSchemaValidator Default => DefaultInstance.Value;

    private NFeXmlSchemaValidator()
    {
        var assembly = typeof(NFeXmlSchemaValidator).Assembly;
        var resolver = new EmbeddedSchemaResolver(assembly, ResourcePrefix, SchemaFiles);
        _schemas = new XmlSchemaSet
        {
            XmlResolver = resolver,
        };

        var readerSettings = new XmlReaderSettings
        {
            Async = false,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = resolver,
            MaxCharactersInDocument = 5_000_000,
        };
        using var schemaStream = resolver.Open(RootSchemaFile);
        using var schemaReader = XmlReader.Create(
            schemaStream,
            readerSettings,
            resolver.UriFor(RootSchemaFile).AbsoluteUri);
        _schemas.Add(NamespaceUri, schemaReader);
        _schemas.Compile();

        _rootElement = _schemas.GlobalElements[
            new XmlQualifiedName("NFe", NamespaceUri)] as XmlSchemaElement
            ?? throw new XmlSchemaException(
                $"O pacote {PackageVersion} não declarou o elemento global NFe.");
    }

    public XmlSchemaValidationResult Validate(XElement nfe)
    {
        ArgumentNullException.ThrowIfNull(nfe);
        if (nfe.Name != XName.Get("NFe", NamespaceUri))
        {
            throw new XmlSchemaValidationException(
                "A validação XSD da NF-e exige o elemento NFe no namespace oficial.");
        }

        var errors = 0;
        var warnings = 0;
        int? firstLine = null;
        int? firstPosition = null;

        nfe.Validate(
            _rootElement,
            _schemas,
            (_, args) =>
            {
                if (args.Severity == XmlSeverityType.Error)
                {
                    errors++;
                }
                else
                {
                    warnings++;
                }

                if (firstLine is null && args.Exception?.LineNumber > 0)
                {
                    firstLine = args.Exception.LineNumber;
                    firstPosition = args.Exception.LinePosition > 0
                        ? args.Exception.LinePosition
                        : null;
                }
            });

        return new XmlSchemaValidationResult(
            errors,
            warnings,
            firstLine,
            firstPosition);
    }

    private sealed class EmbeddedSchemaResolver(
        Assembly assembly,
        string resourcePrefix,
        IEnumerable<string> schemaFiles) : XmlResolver
    {
        private static readonly Uri BaseUri = new("embedded://nfe-schemas/");
        private readonly IReadOnlySet<string> _schemaFiles =
            schemaFiles.ToHashSet(StringComparer.Ordinal);

        public override ICredentials? Credentials
        {
            set { }
        }

        public Stream Open(string fileName)
        {
            if (!_schemaFiles.Contains(fileName))
            {
                throw new XmlException($"Schema local não permitido: {fileName}.");
            }

            return assembly.GetManifestResourceStream($"{resourcePrefix}{fileName}")
                ?? throw new XmlException(
                    $"Recurso XSD incorporado não encontrado: {fileName}.");
        }

        public Uri UriFor(string fileName) => new(BaseUri, fileName);

        public override Uri ResolveUri(Uri? baseUri, string? relativeUri)
        {
            if (string.IsNullOrWhiteSpace(relativeUri))
            {
                throw new XmlException("O schema solicitado não possui nome.");
            }

            var fileName = Path.GetFileName(relativeUri.Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(fileName)
                || !_schemaFiles.Contains(fileName))
            {
                throw new XmlException(
                    $"O pacote XSD tentou acessar um recurso não incorporado: {fileName}.");
            }

            return UriFor(fileName);
        }

        public override object GetEntity(
            Uri absoluteUri,
            string? role,
            Type? ofObjectToReturn)
        {
            if (absoluteUri.Scheme != BaseUri.Scheme
                || absoluteUri.Host != BaseUri.Host)
            {
                throw new XmlException(
                    "A resolução de schemas externos ou de rede está desabilitada.");
            }

            if (ofObjectToReturn is not null && ofObjectToReturn != typeof(Stream))
            {
                throw new XmlException("O resolvedor local fornece somente streams de XSD.");
            }

            var fileName = Path.GetFileName(absoluteUri.AbsolutePath);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                throw new XmlException("O recurso XSD solicitado não possui nome.");
            }

            return Open(fileName);
        }
    }
}

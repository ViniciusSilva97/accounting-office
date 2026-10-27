using System.Collections.Concurrent;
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
    private static readonly ConcurrentDictionary<string, Lazy<NFeXmlSchemaValidator>> Instances =
        new(StringComparer.Ordinal);

    private readonly BusinessFileSchemaPackage _package;
    private readonly XmlSchemaSet _schemas;
    private readonly XmlSchemaElement _rootElement;

    public string PackageVersion => _package.PackageVersion;
    public string SchemaVersion => _package.LayoutVersion;

    private NFeXmlSchemaValidator(BusinessFileSchemaPackage package)
    {
        _package = package;
        var assembly = typeof(NFeXmlSchemaValidator).Assembly;
        var resolver = new EmbeddedSchemaResolver(
            assembly,
            package.ResourcePrefix,
            package.SchemaFiles,
            package.PackageVersion);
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
        using var schemaStream = resolver.Open(package.RootSchemaFile);
        using var schemaReader = XmlReader.Create(
            schemaStream,
            readerSettings,
            resolver.UriFor(package.RootSchemaFile).AbsoluteUri);
        _schemas.Add(package.NamespaceUri, schemaReader);
        _schemas.Compile();

        _rootElement = _schemas.GlobalElements[
            new XmlQualifiedName(
                package.RootElementName,
                package.NamespaceUri)] as XmlSchemaElement
            ?? throw new XmlSchemaException(
                $"O pacote {package.PackageVersion} não declarou o elemento global "
                + $"{package.RootElementName}.");
    }

    public static NFeXmlSchemaValidator ForPackage(
        BusinessFileSchemaPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (!string.Equals(
                package.DocumentType,
                BusinessFileSchemaCatalog.NFeDocumentType,
                StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "O validador NF-e recebeu um pacote de outro tipo de documento.",
                nameof(package));
        }

        var key = $"{package.DocumentType}\u001f{package.LayoutVersion}"
            + $"\u001f{package.PackageVersion}\u001f{package.ResourcePrefix}";
        return Instances.GetOrAdd(
            key,
            _ => new Lazy<NFeXmlSchemaValidator>(
                () => new NFeXmlSchemaValidator(package),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    public XmlSchemaValidationResult Validate(XElement nfe)
    {
        ArgumentNullException.ThrowIfNull(nfe);
        if (nfe.Name != XName.Get(
                _package.RootElementName,
                _package.NamespaceUri))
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
        IEnumerable<string> schemaFiles,
        string packageVersion) : XmlResolver
    {
        private readonly Uri _baseUri = new(
            $"embedded://business-file-schemas/{Uri.EscapeDataString(packageVersion)}/");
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

        public Uri UriFor(string fileName) => new(_baseUri, fileName);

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
            if (absoluteUri.Scheme != _baseUri.Scheme
                || absoluteUri.Host != _baseUri.Host
                || !absoluteUri.AbsolutePath.StartsWith(
                    _baseUri.AbsolutePath,
                    StringComparison.Ordinal))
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

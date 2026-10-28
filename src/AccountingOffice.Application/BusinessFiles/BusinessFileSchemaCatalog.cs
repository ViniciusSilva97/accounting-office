namespace AccountingOffice.Application.BusinessFiles;

public sealed record BusinessFileSchemaPackage(
    string DocumentType,
    string LayoutVersion,
    string PackageVersion,
    string NamespaceUri,
    string RootElementName,
    string RootSchemaFile,
    string ResourcePrefix,
    IReadOnlyList<string> SchemaFiles,
    bool IsActive = true);

public sealed class BusinessFileSchemaCatalog
{
    public const string NFeDocumentType = "NF-e/NFC-e";
    public const string NationalNfseDocumentType = "NFS-e nacional";
    public const string CTeDocumentType = "CT-e";
    public const string MDFeDocumentType = "MDF-e";

    private static readonly Lazy<BusinessFileSchemaCatalog> DefaultInstance =
        new(CreateDefault, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly IReadOnlyDictionary<SchemaKey, BusinessFileSchemaPackage> _activePackages;

    public BusinessFileSchemaCatalog(IEnumerable<BusinessFileSchemaPackage> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);
        var materialized = packages.ToArray();
        if (materialized.Length == 0)
        {
            throw new ArgumentException(
                "O catálogo precisa declarar pelo menos um pacote XSD.",
                nameof(packages));
        }

        foreach (var package in materialized)
        {
            Validate(package);
        }

        var duplicatePackage = materialized
            .GroupBy(package => new
            {
                package.DocumentType,
                package.LayoutVersion,
                package.PackageVersion,
            })
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicatePackage is not null)
        {
            throw new InvalidOperationException(
                $"Pacote XSD duplicado: {duplicatePackage.Key.DocumentType} "
                + $"{duplicatePackage.Key.LayoutVersion} "
                + $"{duplicatePackage.Key.PackageVersion}.");
        }

        var activeGroups = materialized
            .Where(package => package.IsActive)
            .GroupBy(package => new SchemaKey(
                package.DocumentType,
                package.LayoutVersion))
            .ToArray();
        var duplicateActive = activeGroups.FirstOrDefault(group => group.Count() > 1);
        if (duplicateActive is not null)
        {
            throw new InvalidOperationException(
                $"Mais de um pacote XSD ativo para {duplicateActive.Key.DocumentType} "
                + $"{duplicateActive.Key.LayoutVersion}.");
        }

        Packages = materialized;
        _activePackages = activeGroups.ToDictionary(
            group => group.Key,
            group => group.Single());
    }

    public static BusinessFileSchemaCatalog Default => DefaultInstance.Value;

    public IReadOnlyCollection<BusinessFileSchemaPackage> Packages { get; }

    public bool TryGetActive(
        string documentType,
        string layoutVersion,
        out BusinessFileSchemaPackage package)
    {
        if (_activePackages.TryGetValue(
                new SchemaKey(documentType, layoutVersion),
                out var found))
        {
            package = found;
            return true;
        }

        package = null!;
        return false;
    }

    public IReadOnlyCollection<string> GetActiveLayoutVersions(string documentType) =>
        _activePackages
            .Where(pair => string.Equals(
                pair.Key.DocumentType,
                documentType,
                StringComparison.Ordinal))
            .Select(pair => pair.Key.LayoutVersion)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static BusinessFileSchemaCatalog CreateDefault() =>
        new(
            [
                new BusinessFileSchemaPackage(
                    NFeDocumentType,
                    "4.00",
                    "PL_010f_v1.04",
                    "http://www.portalfiscal.inf.br/nfe",
                    "NFe",
                    "nfe_v4.00.xsd",
                    "AccountingOffice.Application.BusinessFiles.Schemas.NFe.PL_010f_v1.04.",
                    [
                        "DFeTiposBasicos_v1.00.xsd",
                        "leiauteNFe_v4.00.xsd",
                        "nfe_v4.00.xsd",
                        "tiposBasico_v4.00.xsd",
                        "xmldsig-core-schema_v1.01.xsd",
                    ]),
                new BusinessFileSchemaPackage(
                    NationalNfseDocumentType,
                    "1.01",
                    "NFSe-ESQUEMAS_XSD-v1.01-20260209",
                    "http://www.sped.fazenda.gov.br/nfse",
                    "NFSe",
                    "NFSe_v1.01.xsd",
                    "AccountingOffice.Application.BusinessFiles.Schemas.NFSe.NFSe-ESQUEMAS_XSD-v1.01-20260209.",
                    [
                        "NFSe_v1.01.xsd",
                        "tiposComplexos_v1.01.xsd",
                        "tiposSimples_v1.01.xsd",
                        "xmldsig-core-schema.xsd",
                    ]),
                new BusinessFileSchemaPackage(
                    CTeDocumentType,
                    "4.00",
                    "PL_CTe_400_NT2026.004_RTC_1.00",
                    "http://www.portalfiscal.inf.br/cte",
                    "CTe",
                    "cte_v4.00.xsd",
                    "AccountingOffice.Application.BusinessFiles.Schemas.CTe.PL_CTe_400_NT2026.004_RTC_1.00.",
                    [
                        "cte_v4.00.xsd",
                        "cteTiposBasico_v4.00.xsd",
                        "tiposGeralCTe_v4.00.xsd",
                        "DFeTiposBasicos_v1.00.xsd",
                        "xmldsig-core-schema_v1.01.xsd",
                    ]),
                new BusinessFileSchemaPackage(
                    MDFeDocumentType,
                    "3.00",
                    "PL_MDFe_300b_NT012025_1.03",
                    "http://www.portalfiscal.inf.br/mdfe",
                    "MDFe",
                    "mdfe_v3.00.xsd",
                    "AccountingOffice.Application.BusinessFiles.Schemas.MDFe.PL_MDFe_300b_NT012025_1.03.",
                    [
                        "mdfe_v3.00.xsd",
                        "mdfeTiposBasico_v3.00.xsd",
                        "tiposGeralMDFe_v3.00.xsd",
                        "xmldsig-core-schema_v1.01.xsd",
                    ]),
            ]);

    private static void Validate(BusinessFileSchemaPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (string.IsNullOrWhiteSpace(package.DocumentType)
            || string.IsNullOrWhiteSpace(package.LayoutVersion)
            || string.IsNullOrWhiteSpace(package.PackageVersion)
            || string.IsNullOrWhiteSpace(package.NamespaceUri)
            || string.IsNullOrWhiteSpace(package.RootElementName)
            || string.IsNullOrWhiteSpace(package.RootSchemaFile)
            || string.IsNullOrWhiteSpace(package.ResourcePrefix)
            || package.SchemaFiles is null
            || package.SchemaFiles.Count == 0
            || !package.SchemaFiles.Contains(
                package.RootSchemaFile,
                StringComparer.Ordinal))
        {
            throw new ArgumentException(
                "A definição do pacote XSD está incompleta.",
                nameof(package));
        }
    }

    private readonly record struct SchemaKey(
        string DocumentType,
        string LayoutVersion);
}

using AccountingOffice.Application.BusinessFiles;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class BusinessFileSchemaCatalogTests
{
    [Fact]
    public void Default_catalog_selects_the_active_nfe_package()
    {
        var found = BusinessFileSchemaCatalog.Default.TryGetActive(
            BusinessFileSchemaCatalog.NFeDocumentType,
            "4.00",
            out var package);

        Assert.True(found);
        Assert.Equal("PL_010f_v1.04", package.PackageVersion);
        Assert.True(package.IsActive);
        Assert.Contains(package.RootSchemaFile, package.SchemaFiles);
    }

    [Fact]
    public void Default_catalog_selects_the_active_national_nfse_package()
    {
        var found = BusinessFileSchemaCatalog.Default.TryGetActive(
            BusinessFileSchemaCatalog.NationalNfseDocumentType,
            "1.01",
            out var package);

        Assert.True(found);
        Assert.Equal("NFSe-ESQUEMAS_XSD-v1.01-20260209", package.PackageVersion);
        Assert.Equal("NFSe_v1.01.xsd", package.RootSchemaFile);
        Assert.Equal(4, package.SchemaFiles.Count);
        Assert.True(package.IsActive);
    }

    [Fact]
    public void Default_catalog_selects_the_active_cte_package()
    {
        var found = BusinessFileSchemaCatalog.Default.TryGetActive(
            BusinessFileSchemaCatalog.CTeDocumentType,
            "4.00",
            out var package);

        Assert.True(found);
        Assert.Equal("PL_CTe_400_NT2026.004_RTC_1.00", package.PackageVersion);
        Assert.Equal("cte_v4.00.xsd", package.RootSchemaFile);
        Assert.Equal(5, package.SchemaFiles.Count);
        Assert.True(package.IsActive);
    }

    [Fact]
    public void Default_catalog_selects_the_active_mdfe_package()
    {
        var found = BusinessFileSchemaCatalog.Default.TryGetActive(
            BusinessFileSchemaCatalog.MDFeDocumentType,
            "3.00",
            out var package);

        Assert.True(found);
        Assert.Equal("PL_MDFe_300b_NT012025_1.03", package.PackageVersion);
        Assert.Equal("mdfe_v3.00.xsd", package.RootSchemaFile);
        Assert.Equal(4, package.SchemaFiles.Count);
        Assert.True(package.IsActive);
    }

    [Fact]
    public void Legacy_package_can_coexist_with_one_active_package()
    {
        var catalog = new BusinessFileSchemaCatalog(
            [
                Package("pacote-anterior", isActive: false),
                Package("pacote-atual", isActive: true),
            ]);

        var found = catalog.TryGetActive(
            BusinessFileSchemaCatalog.NFeDocumentType,
            "4.00",
            out var package);

        Assert.True(found);
        Assert.Equal("pacote-atual", package.PackageVersion);
        Assert.Equal(2, catalog.Packages.Count);
    }

    [Fact]
    public void Two_active_packages_for_the_same_layout_are_rejected()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new BusinessFileSchemaCatalog(
                [
                    Package("pacote-a", isActive: true),
                    Package("pacote-b", isActive: true),
                ]));

        Assert.Contains("Mais de um pacote XSD ativo", exception.Message);
    }

    [Fact]
    public void Unknown_layout_is_not_selected()
    {
        var found = BusinessFileSchemaCatalog.Default.TryGetActive(
            BusinessFileSchemaCatalog.NFeDocumentType,
            "3.10",
            out _);

        Assert.False(found);
    }

    private static BusinessFileSchemaPackage Package(
        string packageVersion,
        bool isActive) =>
        new(
            BusinessFileSchemaCatalog.NFeDocumentType,
            "4.00",
            packageVersion,
            "http://www.portalfiscal.inf.br/nfe",
            "NFe",
            "nfe_v4.00.xsd",
            $"Schemas.{packageVersion}.",
            ["nfe_v4.00.xsd"],
            isActive);
}

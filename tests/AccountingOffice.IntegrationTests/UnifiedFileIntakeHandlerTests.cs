using AccountingOffice.Application.UnifiedFiles;
using AccountingOffice.Domain.Common;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class UnifiedFileIntakeHandlerTests
{
    [Theory]
    [InlineData("documento.pdf", UnifiedFileKind.Document)]
    [InlineData("imagem.PNG", UnifiedFileKind.Document)]
    [InlineData("foto.JpEg", UnifiedFileKind.Document)]
    [InlineData("nota.xml", UnifiedFileKind.BusinessFile)]
    [InlineData("extrato.OFX", UnifiedFileKind.BusinessFile)]
    [InlineData("ponto.afd", UnifiedFileKind.BusinessFile)]
    [InlineData("jornada.aej", UnifiedFileKind.BusinessFile)]
    [InlineData("../seguro/retorno.ret", UnifiedFileKind.BusinessFile)]
    public void Supported_extension_is_routed_to_expected_pipeline(
        string fileName,
        UnifiedFileKind expected)
    {
        Assert.Equal(expected, UnifiedFileIntakeHandler.Classify(fileName));
    }

    [Fact]
    public void Unsupported_extension_is_rejected_with_complete_guidance()
    {
        var exception = Assert.Throws<DomainValidationException>(
            () => UnifiedFileIntakeHandler.Classify("arquivo.exe"));

        Assert.Contains("PDF", exception.Message, StringComparison.Ordinal);
        Assert.Contains("XML", exception.Message, StringComparison.Ordinal);
    }
}


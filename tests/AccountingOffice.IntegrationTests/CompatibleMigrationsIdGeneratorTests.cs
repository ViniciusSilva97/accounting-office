using AccountingOffice.Infrastructure.Persistence;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class CompatibleMigrationsIdGeneratorTests
{
    [Theory]
    [InlineData("202610150001_InitialDotNet", "InitialDotNet")]
    [InlineData("202610260001_Add_Business_File_References", "Add_Business_File_References")]
    [InlineData("20261112000300_AddFiscalUnassignedAlerts", "AddFiscalUnassignedAlerts")]
    [InlineData("20261112000300_Nome_com_acentuação", "Nome_com_acentuação")]
    public void Historical_and_standard_identifiers_preserve_the_complete_name(string id, string name)
    {
        var generator = new CompatibleMigrationsIdGenerator();
        Assert.True(generator.IsValidId(id));
        Assert.Equal(name, generator.GetName(id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("AddOfficeAssistantSetting")]
    [InlineData("202611100001")]
    [InlineData("202611100001_")]
    [InlineData("2026111000010_Name")]
    [InlineData("202611100001000_Name")]
    [InlineData("2026abcdef01_Name")]
    public void Names_and_malformed_prefixes_are_not_identifiers(string value) =>
        Assert.False(new CompatibleMigrationsIdGenerator().IsValidId(value));

    [Fact]
    public async Task New_identifiers_use_the_standard_format_and_are_unique_under_concurrency()
    {
        var generator = new CompatibleMigrationsIdGenerator();
        var first = generator.GenerateId("Sequential");
        var second = generator.GenerateId("Sequential");
        Assert.True(string.CompareOrdinal(first, second) < 0);
        var ids = await Task.WhenAll(Enumerable.Range(0, 64)
            .Select(_ => Task.Run(() => generator.GenerateId("Concurrent"))));
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id =>
        {
            Assert.Matches("^[0-9]{14}_Concurrent$", id);
            Assert.True(generator.IsValidId(id));
            Assert.Equal("Concurrent", generator.GetName(id));
        });
    }
}

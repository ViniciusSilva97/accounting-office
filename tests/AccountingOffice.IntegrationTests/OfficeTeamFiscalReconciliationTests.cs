using System.Net;
using System.Text;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Fiscal_reconciliation_compares_two_files_without_an_erp_connection()
    {
        await using var scenario = await OfficeScenario.CreateAsync(withOtherClient: false);
        using var portal = await AppointmentPortalBrowserAsync(scenario.Factory, scenario.ClientId, scenario.ContactId);
        var path = $"/clients/{scenario.ClientId}/fiscal-routine/reconciliation";
        var form = await scenario.Colleague.GetStringAsync(path + "?competencia=2026-12");
        var token = ExtractAntiforgeryToken(form);
        const string header = "competencia;cnpj;chave;valor\n";
        string Row(int n, string amount) => $"2026-12;00000000000100;{n:D44};{amount}\n";
        var office = header + Row(1, "150,00") + Row(2, "220,00") + Row(3, "75,00");
        var erp = header + Row(1, "150") + Row(2, "225,00") + Row(4, "90,00");

        async Task<string> CompareAsync(string export)
        {
            using var fields = new MultipartFormDataContent
            {
                { new StringContent("2026-12"), "competencia" },
                { new StringContent(token), "__RequestVerificationToken" },
                { new StringContent(office, Encoding.UTF8, "text/csv"), "officeFile", "controle.csv" },
                { new StringContent(export, Encoding.UTF8, "text/csv"), "erpFile", "exportacao.csv" },
            };
            using var response = await scenario.Colleague.PostAsync(path, fields);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        }

        var comparison = await CompareAsync(erp);
        Assert.Contains("Iguais: 1", comparison);
        Assert.Contains("Valor divergente", comparison);
        Assert.Contains("Só no ERP", comparison);
        Assert.Contains("Só no escritório", comparison);
        Assert.Contains("225,00", comparison);
        var invalid = await CompareAsync(erp + Row(2, "225,00"));
        Assert.Contains("estabelecimento e chave duplicados", invalid);
        Assert.DoesNotContain("Resultado da comparação", invalid);

        using var denied = await portal.GetAsync(path + "?competencia=2026-12");
        Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.Redirect, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
    }
}

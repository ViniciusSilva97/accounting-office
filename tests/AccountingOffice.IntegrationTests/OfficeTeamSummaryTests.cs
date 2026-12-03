using System.Net;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyOfficeSummary(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId, string path)
    {
        Guid failedFileId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var client = await db.Clients.SingleAsync(row => row.Id == clientId);
            var other = await db.Clients.SingleAsync(row => row.LegalName == "Outra empresa fiscal");
            var member = await db.TeamMembers.SingleAsync(row => row.Email == "admin@example.com");
            var now = factory.Clock.FixedNow!.Value;

            BusinessFile AddFile(Guid ownerId, string name, char hash)
            {
                var file = BusinessFile.Create(client.OfficeId, ownerId, BusinessFileActorKind.OfficeMember,
                    member.Id, new StoredBusinessFileData($"business-files/{name}", name,
                        "application/xml", 512, new string(hash, 64)), now);
                db.Set<BusinessFile>().Add(file);
                return file;
            }

            var failed = AddFile(clientId, "falha-visivel.xml", 'a');
            failedFileId = failed.Id;
            failed.FailAnalysis(failed.BeginAnalysis("Teste", "1.0", now).Id, "Falha fictícia.", now);
            var hidden = AddFile(other.Id, "falha-outra-carteira.xml", 'b');
            hidden.FailAnalysis(hidden.BeginAnalysis("Teste", "1.0", now).Id, "Falha fictícia.", now);
            AddFile(clientId, "arquivo-na-fila.xml", 'c').Queue(now);
            await db.SaveChangesAsync();
        }

        var response = await colleague.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Resumo do escritório", html);
        Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-01", html);
        Assert.Contains($"/clients/{clientId}/fiscal-routine?competencia=2025-08", html);
        Assert.DoesNotContain($"/clients/{clientId}/fiscal-routine?competencia=2025-09", html);
        Assert.Contains($"/clients/{clientId}/requests#request-", html);
        Assert.Contains("Teste de menção", html);
        Assert.Contains($"/clients/{clientId}/business-files#file-{failedFileId}", html);
        Assert.Contains("falha-visivel.xml", html);
        Assert.DoesNotContain("arquivo-na-fila.xml", html);
        Assert.DoesNotContain("Outra empresa fiscal", html);
        Assert.DoesNotContain("falha-outra-carteira.xml", html);
        Assert.Contains("falha-outra-carteira.xml", await admin.GetStringAsync(path));
    }
}

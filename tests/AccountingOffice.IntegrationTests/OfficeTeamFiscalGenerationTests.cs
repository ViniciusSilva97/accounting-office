using System.Net;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    private static async Task VerifyFiscalGeneration(AccountingOfficeApiFactory factory,
        HttpClient admin, HttpClient colleague, Guid clientId, Guid adminId)
    {
        const string path = "/clients/fiscal-routines/generate";
        const string period = "2027-06";
        using var anonymous = Browser(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(path + "?competencia=2027-13")).StatusCode);
        Assert.Contains(path, await colleague.GetStringAsync("/clients/fiscal-routines"));

        Guid otherId;
        Guid foreignId;
        Guid suspendedId;
        Guid closedId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            otherId = await db.Clients.Where(client => client.LegalName == "Outra empresa fiscal")
                .Select(client => client.Id).SingleAsync();
            var actor = await db.TeamMembers.SingleAsync(member => member.Id == adminId);
            var foreign = await db.TeamMembers.SingleAsync(member => member.Email == "foreign@example.com");
            Client AddClient(TeamMember owner, string name, string taxId, ClientStatus status)
            {
                var client = Client.Register(owner, owner,
                    new ClientRegistrationData(EntityType.Company, taxId, name, name,
                        ServiceScope.Mixed, null, null, new DateOnly(2026, 11, 1)),
                    new DateOnly(2026, 11, 1), DateTimeOffset.UtcNow);
                db.Clients.Add(client);
                db.Entry(client).Property(row => row.Status).CurrentValue = status;
                return client;
            }

            db.Entry(foreign).Property(member => member.IsActive).CurrentValue = true;
            foreignId = AddClient(foreign, "Cliente estrangeiro ao escritório",
                "11.111.111/0002-11", ClientStatus.Active).Id;
            db.Entry(foreign).Property(member => member.IsActive).CurrentValue = false;
            suspendedId = AddClient(actor, "Cliente suspenso para geração",
                "11.111.111/0003-11", ClientStatus.Suspended).Id;
            closedId = AddClient(actor, "Cliente encerrado para geração",
                "11.111.111/0004-11", ClientStatus.Closed).Id;
            await db.SaveChangesAsync();
        }

        var preview = await colleague.GetAsync(path + "?competencia=" + period);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.True(preview.Headers.CacheControl?.NoStore);
        var html = await preview.Content.ReadAsStringAsync();
        var colleagueToken = ExtractAntiforgeryToken(html);
        Assert.Contains($"value=\"{clientId}\"", html);
        Assert.DoesNotContain(otherId.ToString(), html);
        Assert.DoesNotContain(foreignId.ToString(), html);
        var adminPreview = await admin.GetStringAsync(path + "?competencia=" + period);
        var adminToken = ExtractAntiforgeryToken(adminPreview);
        Assert.Contains($"value=\"{otherId}\"", adminPreview);
        Assert.DoesNotContain(suspendedId.ToString(), adminPreview);
        Assert.DoesNotContain(closedId.ToString(), adminPreview);
        Assert.DoesNotContain(foreignId.ToString(), adminPreview);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalGeneration(admin, "", period, [clientId])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalGeneration(admin, adminToken, period, [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostFiscalGeneration(admin, adminToken, period,
            Enumerable.Repeat(clientId, 101).ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostFiscalGeneration(colleague, colleagueToken, period, [clientId, otherId])).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostFiscalGeneration(admin, adminToken, period, [clientId, foreignId])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await PostFiscalGeneration(admin, adminToken, period, [clientId, suspendedId])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await PostFiscalGeneration(admin, adminToken, period, [clientId, closedId])).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostFiscalGeneration(admin, adminToken, period,
            [clientId, Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")])).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            Assert.False(await db.Set<FiscalRoutine>().AnyAsync(row => row.Period == new DateOnly(2027, 6, 1)));
        }

        var individualPath = $"/clients/{clientId}/fiscal-routine";
        var individualToken = ExtractAntiforgeryToken(await admin.GetStringAsync(individualPath + "?competencia=" + period));
        Assert.All(await Task.WhenAll(
            PostFiscalGeneration(admin, adminToken, period, [clientId, otherId, clientId]),
            PostFiscalGeneration(colleague, colleagueToken, period, [clientId]),
            PostFiscalRoutine(admin, individualPath, "Start", individualToken, period)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Equal(HttpStatusCode.Redirect,
            (await PostFiscalGeneration(admin, adminToken, period, [clientId, otherId])).StatusCode);
        Assert.Contains("Rotina já iniciada", WebUtility.HtmlDecode(await colleague.GetStringAsync(path + "?competencia=" + period)));

        // A geração repetida preserva o planejamento e o avanço da competência antiga.
        Assert.Equal(HttpStatusCode.Redirect,
            (await PostFiscalGeneration(admin, adminToken, "2026-11", [clientId])).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var rows = await db.Set<FiscalRoutine>().Where(row => row.Period == new DateOnly(2027, 6, 1)).ToListAsync();
            Assert.Equal(2, rows.Count);
            var office = await db.Offices.SingleAsync(row => row.Id == rows[0].OfficeId);
            Assert.All(rows, row =>
            {
                Assert.Equal(office.GetFiscalChecklist().ReviewTitle, row.ReviewTitle);
                Assert.Equal(0, row.CompletedSteps);
                Assert.Null(row.AssigneeId);
                Assert.Null(row.DueDate);
            });
            var ids = rows.Select(row => row.Id).ToArray();
            var audit = await db.AuditEvents.Where(row => ids.Contains(row.ObjectId)
                && row.Action == "fiscal_routine.started").ToListAsync();
            Assert.Equal(2, audit.Count);
            Assert.All(rows, row => Assert.Single(audit, entry => entry.ObjectId == row.Id));
            var old = await db.Set<FiscalRoutine>().SingleAsync(row =>
                row.ClientId == clientId && row.Period == new DateOnly(2026, 11, 1));
            Assert.Equal(3, old.CompletedSteps);
            Assert.NotNull(old.AssigneeId);
            Assert.Equal(new DateOnly(2000, 1, 1), old.DueDate);

            var service = scope.ServiceProvider.GetRequiredService<IFiscalRoutineService>();
            await Assert.ThrowsAsync<AccountingOffice.Domain.Common.DomainValidationException>(() =>
                service.GenerateAsync(adminId, new DateOnly(2027, 6, 2), [clientId], default));
        }

        factory.Clock.FixedNow = new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
        try
        {
            Assert.Contains("value=\"2026-11\"", await colleague.GetStringAsync(path));
        }
        finally
        {
            factory.Clock.FixedNow = null;
        }
    }

    private static Task<HttpResponseMessage> PostFiscalGeneration(HttpClient browser,
        string token, string period, IReadOnlyCollection<Guid> clientIds) =>
        browser.PostAsync("/clients/fiscal-routines/generate", new FormUrlEncodedContent(
            new[]
            {
                new KeyValuePair<string, string>("__RequestVerificationToken", token),
                new KeyValuePair<string, string>("Competencia", period),
            }.Concat(clientIds.Select(id => new KeyValuePair<string, string>("ClientIds", id.ToString())))));
}

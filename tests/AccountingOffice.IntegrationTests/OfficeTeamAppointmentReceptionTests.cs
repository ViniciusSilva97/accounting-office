using System.Net;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Domain.Appointments;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed partial class OfficeTeamFlowTests
{
    [Fact]
    public async Task Reception_forms_record_arrival_admission_finish_and_preserve_the_designated_participants()
    {
        await using var s = await OfficeScenario.CreateAsync();
        var start = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1).AddHours(13), TimeSpan.Zero);
        s.Factory.Clock.FixedNow = start.AddHours(-1);
        var chat = await AppointmentConversationAsync(s.Factory, s.ClientId, s.ContactId, "Recepção fictícia");
        var id = Guid.NewGuid();
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAppointmentService>();
            await service.RequestAsync(s.ClientId, s.ContactId, id, chat, start, default);
            await service.ConfirmAsync(s.MemberId, id, default);
            await service.RequestAsync(s.ClientId, s.ContactId, Guid.NewGuid(), chat, start.AddDays(1), default);
        }
        using var portal = await AppointmentPortalBrowserAsync(s.Factory, s.ClientId, s.ContactId);
        var portalHtml = await portal.GetStringAsync("/portal/appointments");
        Assert.DoesNotContain("Estou na recepção", portalHtml);
        var portalToken = ExtractAntiforgeryToken(portalHtml);
        Task<HttpResponseMessage> Arrive(string csrf) => portal.PostAsync("/portal/appointments?handler=Arrive",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = csrf,
                ["appointmentId"] = id.ToString() }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Arrive("")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Arrive(portalToken)).StatusCode); // Too early.
        s.Factory.Clock.FixedNow = start.AddMinutes(-10);
        Assert.Contains("Estou na recepção", WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/appointments")));
        Assert.All(await Task.WhenAll(Arrive(portalToken), Arrive(portalToken)),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Contains("aguardando admissão", WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/appointments")));
        var memberToken = ExtractAntiforgeryToken(await s.Colleague.GetStringAsync("/appointments"));
        var adminToken = ExtractAntiforgeryToken(await s.Admin.GetStringAsync("/appointments"));
        Task<HttpResponseMessage> Change(HttpClient browser, string csrf, string handler) =>
            browser.PostAsync("/appointments?handler=" + handler, new FormUrlEncodedContent(new Dictionary<string, string>
            { ["__RequestVerificationToken"] = csrf, ["appointmentId"] = id.ToString() }));
        Assert.Equal(HttpStatusCode.BadRequest, (await Change(s.Colleague, "", "Admit")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Change(s.Colleague, memberToken, "Admit")).StatusCode); // Before start.
        Assert.Equal(HttpStatusCode.Forbidden, (await Change(s.Admin, adminToken, "Admit")).StatusCode);

        async Task RejectRewrite(string field, object? value)
        {
            await using var scope = s.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
            var item = await db.Set<Appointment>().SingleAsync(row => row.Id == id);
            db.Entry(item).Property(field).CurrentValue = value;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await RejectRewrite(nameof(Appointment.ArrivedAt), start.AddMinutes(-5));
        s.Factory.Clock.FixedNow = start;
        Assert.Contains("Admitir cliente", await s.Colleague.GetStringAsync("/appointments"));
        Assert.All(await Task.WhenAll(Change(s.Colleague, memberToken, "Admit"), Change(s.Colleague, memberToken, "Admit")),
            response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));
        Assert.Contains("Atendimento iniciado", await portal.GetStringAsync("/portal/appointments"));
        await RejectRewrite(nameof(Appointment.AdmittedAt), start.AddMinutes(1));
        await RejectRewrite(nameof(Appointment.AdmittedById), s.AdminId);
        await using (var scope = s.Factory.Services.CreateAsyncScope())
        {
            var overview = await scope.ServiceProvider.GetRequiredService<IAppointmentService>().ReadOfficeAsync(s.MemberId, default);
            Assert.Equal(id, overview.Appointments[0].Id); // Current reception precedes later proposals.
        }
        s.Factory.Clock.FixedNow = start.AddMinutes(5);
        Assert.Equal(HttpStatusCode.Forbidden, (await Change(s.Admin, adminToken, "Finish")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Change(s.Colleague, "", "Finish")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Change(s.Colleague, memberToken, "Finish")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await Change(s.Colleague, memberToken, "Finish")).StatusCode);
        Assert.Contains("Atendimento encerrado pelo responsável", WebUtility.HtmlDecode(await portal.GetStringAsync("/portal/appointments")));
        Assert.Equal(HttpStatusCode.OK, (await Arrive(portalToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Change(s.Colleague, memberToken, "Admit")).StatusCode);
        await RejectRewrite(nameof(Appointment.FinishedAt), start.AddMinutes(6));
        await using var finalScope = s.Factory.Services.CreateAsyncScope();
        var finalDb = finalScope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
        var restored = await finalDb.Set<Appointment>().AsNoTracking().SingleAsync(row => row.Id == id);
        Assert.Equal(start.AddMinutes(-10), restored.ArrivedAt);
        Assert.Equal(start, restored.AdmittedAt);
        Assert.Equal(start.AddMinutes(5), restored.FinishedAt);
        Assert.Equal(s.MemberId, restored.AdmittedById);
        Assert.Equal(s.MemberId, restored.FinishedById);
        Assert.Equal(AppointmentStatus.Confirmed, restored.Status);
        var events = await finalDb.Set<AppointmentActivity>().Where(row => row.AppointmentId == id).ToArrayAsync();
        Assert.Equal(5, events.Length);
        Assert.Equal(s.ContactId, Assert.Single(events, row => row.Type == AppointmentActivityType.Arrived).ActorId);
        Assert.Equal(s.MemberId, Assert.Single(events, row => row.Type == AppointmentActivityType.Admitted).ActorId);
        Assert.Equal(s.MemberId, Assert.Single(events, row => row.Type == AppointmentActivityType.Finished).ActorId);
    }
}

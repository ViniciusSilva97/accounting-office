using AccountingOffice.Api.Security;
using AccountingOffice.Application.Appointments;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.Features;

namespace AccountingOffice.Api.Video;

public static class RecordingCaptureEndpoints
{
    public sealed record StartRequest(Guid AppointmentId, Guid OperationId, Guid ConsentId, string ConnectionId);
    public sealed record CompleteRequest(int Chunks, long Bytes, string ManifestHash);
    public static IEndpointRouteBuilder MapRecordingCapture(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/video/recordings").RequireAuthorization("AppointmentRoom");
        group.MapGet("/status/{appointmentId:guid}", async (Guid appointmentId, HttpContext context, MessageReadSession sessions, IAppointmentRecordingCaptureService captures, IAppointmentRecordingConsentService consents, CancellationToken ct) =>
        {
            if (context.User.HasClaim(AccountingClaimTypes.UserKind, ApplicationUserKind.ClientContact.ToString()))
            {
                var actor = await sessions.PortalAsync(context.User);
                return Results.Ok(new { capture = await captures.StatusPortalAsync(actor.ClientId, actor.ClientContactId, appointmentId, ct), consent = await consents.ReadConsentPortalAsync(actor.ClientId, actor.ClientContactId, appointmentId, ct) });
            }
            var office = await sessions.OfficeAsync(context.User);
            return Results.Ok(new { capture = await captures.StatusOfficeAsync(office.TeamMemberId, appointmentId, ct), consent = await consents.ReadConsentOfficeAsync(office.TeamMemberId, appointmentId, ct) });
        });
        group.MapPost("/start", async (HttpContext context, IAntiforgery csrf, MessageReadSession sessions, IAppointmentRecordingCaptureService captures, CancellationToken ct) =>
        {
            if (!await VerifyAsync(context, csrf, 16384)) return Results.BadRequest();
            var actor = await sessions.OfficeAsync(context.User);
            var input = await context.Request.ReadFromJsonAsync<StartRequest>(ct) ?? throw new BadHttpRequestException("Pedido inválido.");
            return Results.Ok(await captures.StartAsync(actor.UserId, input.AppointmentId, input.OperationId, input.ConsentId, input.ConnectionId, ct));
        });
        group.MapPost("/{id:guid}/heartbeat", async (Guid id, HttpContext context, IAntiforgery csrf, MessageReadSession sessions, IAppointmentRecordingCaptureService captures, CancellationToken ct) =>
        {
            if (!await VerifyAsync(context, csrf, 1024)) return Results.BadRequest();
            return Results.Ok(await captures.HeartbeatAsync((await sessions.OfficeAsync(context.User)).UserId, id, ct));
        });
        group.MapPost("/{id:guid}/seal", async (Guid id, HttpContext context, IAntiforgery csrf, MessageReadSession sessions, IAppointmentRecordingCaptureService captures, CancellationToken ct) =>
        {
            if (!await VerifyAsync(context, csrf, 1024)) return Results.BadRequest();
            return Results.Ok(await captures.SealAsync((await sessions.OfficeAsync(context.User)).UserId, id, ct));
        });
        group.MapPost("/{id:guid}/chunks/{sequence:int}", async (Guid id, int sequence, HttpContext context, IAntiforgery csrf, MessageReadSession sessions, IAppointmentRecordingCaptureService captures, CancellationToken ct) =>
        {
            if (!await VerifyAsync(context, csrf, 2097152)) return Results.BadRequest();
            var actor = await sessions.OfficeAsync(context.User);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await captures.AppendAsync(actor.UserId, id, sequence, context.Request.Headers["X-Chunk-SHA256"].ToString(), context.Request.Body, timeout.Token);
            return Results.NoContent();
        });
        group.MapPost("/{id:guid}/complete", async (Guid id, HttpContext context, IAntiforgery csrf, MessageReadSession sessions, IAppointmentRecordingCaptureService captures, CancellationToken ct) =>
        {
            if (!await VerifyAsync(context, csrf, 16384)) return Results.BadRequest();
            var actor = await sessions.OfficeAsync(context.User);
            var input = await context.Request.ReadFromJsonAsync<CompleteRequest>(ct) ?? throw new BadHttpRequestException("Manifesto inválido.");
            await captures.CompleteAsync(actor.UserId, id, input.Chunks, input.Bytes, input.ManifestHash, ct); return Results.NoContent();
        });
        group.MapPost("/{id:guid}/interrupt", async (Guid id, HttpContext context, IAntiforgery csrf, MessageReadSession sessions, IAppointmentRecordingCaptureService captures, CancellationToken ct) =>
        {
            if (!await VerifyAsync(context, csrf, 1024)) return Results.BadRequest();
            await captures.InterruptAsync((await sessions.OfficeAsync(context.User)).UserId, id, ct); return Results.NoContent();
        });
        return routes;
    }
    private static async Task<bool> VerifyAsync(HttpContext context, IAntiforgery csrf, long maximum)
    {
        var limit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = maximum;
        if (context.Request.ContentLength > maximum) return false;
        try { await csrf.ValidateRequestAsync(context); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }
}

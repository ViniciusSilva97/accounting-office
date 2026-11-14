
namespace AccountingOffice.Api.Endpoints;

public static class RealtimeEndpoints
{
    public static IEndpointRouteBuilder MapOfficeRealtime(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHub<AccountingOffice.Api.Realtime.LiveHub>("/api/live/hub", options => options.CloseOnAuthenticationExpiration = true);
        endpoints.MapGet("/api/live/state", async (HttpContext context, Guid? clientId, AccountingOffice.Api.Realtime.LiveStateReader reader, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await reader.ReadAsync(context.User, clientId, ct));
        }).RequireAuthorization();

        endpoints.MapPost("/api/live/message", async (HttpContext context, Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery,
            AccountingOffice.Api.Realtime.LiveMessageInput input, AccountingOffice.Api.Realtime.LiveMessageService service, CancellationToken ct) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
            await service.SendAsync(context.User, input, ct);
            return Results.NoContent();
        }).RequireAuthorization();
        endpoints.MapGet("/api/live/push", (AccountingOffice.Api.Realtime.BrowserPushService service) =>
            Results.Ok(new { enabled = service.Enabled, publicKey = service.PublicKey })).RequireAuthorization();
        endpoints.MapPost("/api/live/push", async (HttpContext context, Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery,
            AccountingOffice.Api.Realtime.PushInput input, AccountingOffice.Api.Realtime.BrowserPushService service, CancellationToken ct) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
            await service.SubscribeAsync(context.User, input, ct);
            return Results.NoContent();
        }).RequireAuthorization();
        endpoints.MapPost("/api/live/push/remove", async (HttpContext context, Microsoft.AspNetCore.Antiforgery.IAntiforgery antiforgery,
            AccountingOffice.Api.Realtime.PushInput input, AccountingOffice.Api.Realtime.BrowserPushService service, CancellationToken ct) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
            await service.UnsubscribeAsync(context.User, input.Endpoint, ct);
            return Results.NoContent();
        }).RequireAuthorization();
        return endpoints;
    }
}

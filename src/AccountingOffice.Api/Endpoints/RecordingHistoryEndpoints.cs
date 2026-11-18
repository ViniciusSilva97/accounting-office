using AccountingOffice.Api.Security;
using AccountingOffice.Application.Appointments;

namespace AccountingOffice.Api.Endpoints;

public static class RecordingHistoryEndpoints
{
    public static IEndpointRouteBuilder MapRecordingHistory(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/recordings").RequireAuthorization();
        group.MapMethods("/{id:guid}/content", ["GET", "HEAD"], (Guid id, HttpContext context,
            RecordingHistorySession sessions, IRecordingHistoryService history, CancellationToken ct) =>
            ContentAsync(id, false, context, sessions, history, ct));
        group.MapMethods("/{id:guid}/download", ["GET", "HEAD"], (Guid id, HttpContext context,
            RecordingHistorySession sessions, IRecordingHistoryService history, CancellationToken ct) =>
            ContentAsync(id, true, context, sessions, history, ct));
        return routes;
    }

    private static async Task<IResult> ContentAsync(Guid id, bool download, HttpContext context,
        RecordingHistorySession sessions, IRecordingHistoryService history, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        var stream = await history.OpenAsync(await sessions.UserIdAsync(context.User), id, download, ct);
        return Results.Stream(stream, "video/webm", fileDownloadName: download ? $"gravacao-{id:N}.webm" : null,
            enableRangeProcessing: true);
    }
}

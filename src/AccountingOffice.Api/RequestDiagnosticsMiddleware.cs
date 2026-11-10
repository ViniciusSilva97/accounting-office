using System.Diagnostics;

namespace AccountingOffice.Api;

public sealed class RequestDiagnosticsMiddleware(
    RequestDelegate next,
    ILogger<RequestDiagnosticsMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = context.TraceIdentifier;
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
        var method = context.Request.Method is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS"
            ? context.Request.Method
            : "OTHER";
        var started = Stopwatch.GetTimestamp();

        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Request-Id"] = requestId;
            return Task.CompletedTask;
        });

        try
        {
            await next(context);
        }
        finally
        {
            var status = context.Response.StatusCode;
            if (status >= StatusCodes.Status400BadRequest)
            {
                logger.Log(
                    status >= StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Information,
                    "HTTP {Method} {Route} respondeu {StatusCode} em {ElapsedMs} ms. Requisição {RequestId}",
                    method, route, status, Stopwatch.GetElapsedTime(started).TotalMilliseconds, requestId);
            }
        }
    }
}

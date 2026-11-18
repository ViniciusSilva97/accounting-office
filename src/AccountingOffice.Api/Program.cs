using AccountingOffice.Api.Endpoints;
using AccountingOffice.Api.Configuration;
using AccountingOffice.Api.Video;
using System.Text.Json.Serialization;
using AccountingOffice.Api;
using AccountingOffice.Api.Assistant;
using AccountingOffice.Api.Contracts;
using AccountingOffice.Api.Security;
using AccountingOffice.Application;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Portal;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence;
using AccountingOffice.Infrastructure.Storage;
using AccountingOffice.Infrastructure.Search;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

if (args.FirstOrDefault() is "generate-vapid-keys")
{
    var keys = WebPush.VapidHelper.GenerateVapidKeys();
    Console.WriteLine($"WebPush__PublicKey={keys.PublicKey}");
    Console.WriteLine($"WebPush__PrivateKey={keys.PrivateKey}");
    return;
}

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("AccountingOffice")
    ?? throw new InvalidOperationException(
        "A conexão ConnectionStrings:AccountingOffice não foi configurada.");

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["requestId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddRazorPages();
builder.Services.AddScoped<OfficeAssistantSettings>();
builder.Services.AddScoped<MessageReadSession>();
builder.Services.AddScoped<RecordingHistorySession>();
builder.Services.AddHttpClient<OllamaAssistantClient>("office-assistant", client =>
    {
        if (Uri.TryCreate(builder.Configuration["Assistant:OllamaUrl"], UriKind.Absolute, out var url)
            && url.Scheme == Uri.UriSchemeHttp && (url.IsLoopback || url.Host == "ollama"))
            client.BaseAddress = new Uri(url.GetLeftPart(UriPartial.Authority) + "/");
        client.Timeout = TimeSpan.FromSeconds(90);
        client.MaxResponseContentBufferSize = 64 * 1024;
    })
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 4096);
builder.Services.AddAppointmentVideo(builder.Configuration, builder.Environment);
builder.Services.AddRecordingCapture(builder.Configuration, builder.Environment);
builder.Services.AddScoped<AccountingOffice.Api.Realtime.LiveStateReader>();
builder.Services.AddScoped<AccountingOffice.Api.Realtime.PortalMessageReadService>();
builder.Services.AddScoped<AccountingOffice.Api.Realtime.OfficeMessageReadService>();
builder.Services.AddScoped<AccountingOffice.Api.Realtime.LiveMessageService>();
builder.Services.AddScoped<AccountingOffice.Api.Realtime.BrowserPushService>();
builder.Services.AddHostedService<AccountingOffice.Api.Realtime.BrowserPushWorker>();
builder.Services.AddHttpClient("web-push", client => client.Timeout = TimeSpan.FromSeconds(10))
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("AccountingOffice");
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
}

builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
    options.TokenLifespan = TimeSpan.FromMinutes(30));
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.Zero);
builder.Services.Configure<PasswordResetDeliveryOptions>(
    builder.Configuration.GetSection(PasswordResetDeliveryOptions.SectionName));
builder.Services.Configure<ClientDocumentStorageOptions>(
    builder.Configuration.GetSection(ClientDocumentStorageOptions.SectionName));
builder.Services.Configure<BusinessFileStorageOptions>(
    builder.Configuration.GetSection(BusinessFileStorageOptions.SectionName));
builder.Services.AddSingleton<IPasswordResetEmailSender, PasswordResetEmailSender>();
builder.Services.AddScoped<PasswordResetAuditRecorder>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(connectionString, builder.Configuration);
builder.Services.AddOfficeIdentityPolicies();
builder.Services.AddOfficeProxy(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>(DatabaseHealthCheck.RegistrationName, tags: ["ready"])
    .AddCheck<MeilisearchHealthCheck>(MeilisearchHealthCheck.RegistrationName,
        failureStatus: HealthStatus.Degraded, timeout: TimeSpan.FromSeconds(5));

var app = builder.Build();
app.UseOfficeProxy();
app.UseRouting();
app.UseMiddleware<RequestDiagnosticsMiddleware>();
app.UseExceptionHandler();

app.Use(async (context, next) =>
{
    var configuredOrigin = builder.Configuration["Realtime:PublicOrigin"];
    var expectedOrigin = string.IsNullOrWhiteSpace(configuredOrigin)
        ? $"{context.Request.Scheme}://{context.Request.Host}" : configuredOrigin;
    if ((context.Request.Path.StartsWithSegments("/api/live") || context.Request.Path.StartsWithSegments("/api/video"))
        && context.Request.Headers.TryGetValue("Origin", out var origin)
        && origin != expectedOrigin)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    if (context.Request.Path == "/sw.js") context.Response.Headers.CacheControl = "no-cache";
    await next();
});
app.UseAuthentication();
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true || context.Request.Path.StartsWithSegments("/account"))
        context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseAuthorization();
app.UseStaticFiles();
app.MapOfficeRealtime();
app.MapAppointmentVideo();
app.MapRecordingCapture();
app.MapRecordingHistory();

if (builder.Configuration.GetValue<bool>("Database:ApplyMigrations"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
    await dbContext.Database.MigrateAsync();
}

if (args.FirstOrDefault() is "reset-admin-password")
{
    Environment.ExitCode = await AdminPasswordResetCommand.RunAsync(
        app.Services,
        args.Skip(1).ToArray());
    return;
}

if (args.FirstOrDefault() is "rebuild-search-index")
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<SearchIndexSynchronizer>()
        .RebuildAsync(CancellationToken.None);
    return;
}

app.MapHealthChecks(
    "/health/live",
    new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks(
    "/health/ready",
    new HealthCheckOptions
    {
        Predicate = registration => registration.Tags.Contains("ready"),
    });

app.MapGet(
    "/",
    (HttpContext context) =>
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return Results.Redirect("/account/login");
        }

        var isExternal = context.User.HasClaim(
            AccountingClaimTypes.UserKind,
            ApplicationUserKind.ClientContact.ToString());
        if (!isExternal)
        {
            return Results.Redirect("/dashboard");
        }

        return context.User.HasClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
            ? Results.Redirect("/portal")
            : Results.Redirect("/portal/setup-mfa");
    });
app.MapRazorPages();

app.MapOfficeApi();

app.Run();

public partial class Program;





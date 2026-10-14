using System.Text.Json.Serialization;
using AccountingOffice.Api;
using AccountingOffice.Api.Contracts;
using AccountingOffice.Application;
using AccountingOffice.Application.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Infrastructure;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("AccountingOffice")
    ?? throw new InvalidOperationException(
        "A conexão ConnectionStrings:AccountingOffice não foi configurada.");

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"]);

var app = builder.Build();
app.UseExceptionHandler();

if (builder.Configuration.GetValue<bool>("Database:ApplyMigrations"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AccountingOfficeDbContext>();
    await dbContext.Database.MigrateAsync();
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

var api = app.MapGroup("/api/v1");

api.MapPost(
    "/setup",
    async (
        BootstrapOfficeRequest request,
        BootstrapOfficeHandler handler,
        CancellationToken cancellationToken) =>
    {
        var result = await handler.HandleAsync(
            new BootstrapOfficeCommand(
                request.LegalName,
                request.TradeName,
                request.TaxId,
                request.OfficeEmail,
                request.AdminEmail,
                request.AdminName),
            cancellationToken);
        return Results.Created("/api/v1/setup", result);
    });

api.MapPost(
    "/clients",
    async (
        HttpRequest httpRequest,
        RegisterClientRequest request,
        RegisterClientHandler handler,
        CancellationToken cancellationToken) =>
    {
        var actorId = RequireActor(httpRequest);
        var result = await handler.HandleAsync(
            new RegisterClientCommand(
                actorId,
                request.ResponsibleId,
                request.EntityType,
                request.TaxId,
                request.LegalName,
                request.TradeName,
                request.ServiceScope,
                request.Email,
                request.Phone,
                request.StartOfService),
            cancellationToken);
        return Results.Created($"/api/v1/clients/{result.Id}", result);
    });

api.MapGet(
    "/clients/{clientId:guid}",
    async (
        Guid clientId,
        HttpRequest httpRequest,
        GetClientHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                RequireActor(httpRequest),
                clientId,
                cancellationToken)));

api.MapPost(
    "/clients/{clientId:guid}/onboarding/{taskId:guid}/complete",
    async (
        Guid clientId,
        Guid taskId,
        HttpRequest httpRequest,
        CompleteOnboardingTaskHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                new CompleteOnboardingTaskCommand(
                    RequireActor(httpRequest),
                    clientId,
                    taskId),
                cancellationToken)));

api.MapGet(
    "/clients/{clientId:guid}/audit",
    async (
        Guid clientId,
        HttpRequest httpRequest,
        ListClientAuditHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                RequireActor(httpRequest),
                clientId,
                cancellationToken)));

app.Run();

static Guid RequireActor(HttpRequest request)
{
    if (!request.Headers.TryGetValue("X-Actor-Id", out var values)
        || !Guid.TryParse(values.SingleOrDefault(), out var actorId))
    {
        throw new DomainValidationException(
            "O cabeçalho X-Actor-Id é obrigatório nesta fundação de desenvolvimento.");
    }

    return actorId;
}

public partial class Program;

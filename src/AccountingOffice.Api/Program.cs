using System.Text.Json.Serialization;
using AccountingOffice.Api;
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

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("AccountingOffice")
    ?? throw new InvalidOperationException(
        "A conexão ConnectionStrings:AccountingOffice não foi configurada.");

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddRazorPages();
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
builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
        options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "accounting-office.session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.LoginPath = "/account/login";
    options.AccessDeniedPath = "/account/access-denied";
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(
        "OfficeMember",
        policy => policy.RequireAuthenticatedUser()
            .RequireClaim(
                AccountingClaimTypes.UserKind,
                ApplicationUserKind.OfficeMember.ToString())
            .RequireClaim(AccountingClaimTypes.TeamMemberId)
            .RequireClaim(AccountingClaimTypes.OfficeId))
    .AddPolicy(
        "CanRegisterClients",
        policy => policy.RequireAuthenticatedUser()
            .RequireClaim(AccountingClaimTypes.TeamMemberId)
            .RequireClaim(AccountingClaimTypes.OfficeId)
            .RequireRole(TeamRole.Admin.ToString(), TeamRole.Accountant.ToString()))
    .AddPolicy(
        "ClientPortal",
        policy => policy.RequireAuthenticatedUser()
            .RequireClaim(
                AccountingClaimTypes.UserKind,
                ApplicationUserKind.ClientContact.ToString())
            .RequireClaim(AccountingClaimTypes.PortalAccessEnabled, "true")
            .RequireClaim(AccountingClaimTypes.OfficeId)
            .RequireClaim(AccountingClaimTypes.ClientId)
            .RequireClaim(AccountingClaimTypes.ClientContactId));
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"])
    .AddCheck<MeilisearchHealthCheck>("meilisearch");

var app = builder.Build();
app.UseExceptionHandler();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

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
                request.AdminName,
                request.AdminPassword),
            cancellationToken);
        return Results.Created("/api/v1/setup", result);
    })
    .AllowAnonymous();

api.MapPost(
    "/auth/login",
    async (
        LoginRequest request,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager) =>
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var result = await signInManager.PasswordSignInAsync(
            user,
            request.Password,
            request.RememberMe,
            lockoutOnFailure: true);
        if (result.Succeeded)
        {
            return Results.NoContent();
        }

        return result.RequiresTwoFactor
            ? Results.Json(new { requiresTwoFactor = true }, statusCode: StatusCodes.Status202Accepted)
            : Results.Unauthorized();
    })
    .AllowAnonymous();

api.MapPost(
    "/auth/logout",
    async (SignInManager<ApplicationUser> signInManager) =>
    {
        await signInManager.SignOutAsync();
        return Results.NoContent();
    })
    .RequireAuthorization();

var protectedApi = api.MapGroup(string.Empty).RequireAuthorization("OfficeMember");
protectedApi.MapGet(
    "/dashboard",
    async (
        HttpContext context,
        GetOperationsDashboardHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.TeamMemberId(context.User),
                cancellationToken)));
protectedApi.MapGet(
    "/notifications",
    async (
        HttpContext context,
        int? limit,
        ListInternalNotificationsHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.TeamMemberId(context.User),
                limit ?? 50,
                cancellationToken)));
protectedApi.MapPost(
    "/notifications/{notificationId:guid}/read",
    async (
        Guid notificationId,
        HttpContext context,
        MarkInternalNotificationReadHandler handler,
        CancellationToken cancellationToken) =>
    {
        await handler.HandleAsync(
            new MarkInternalNotificationReadCommand(
                CurrentUser.TeamMemberId(context.User),
                notificationId),
            cancellationToken);
        return Results.NoContent();
    });
protectedApi.MapGet(
    "/clients",
    async (
        HttpContext context,
        ListClientsHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.TeamMemberId(context.User),
                cancellationToken)));
protectedApi.MapPost(
    "/clients",
    async (
        HttpContext context,
        RegisterClientRequest request,
        RegisterClientHandler handler,
        CancellationToken cancellationToken) =>
    {
        var result = await handler.HandleAsync(
            new RegisterClientCommand(
                CurrentUser.TeamMemberId(context.User),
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
    })
    .RequireAuthorization("CanRegisterClients");
protectedApi.MapGet(
    "/clients/{clientId:guid}",
    async (
        Guid clientId,
        HttpContext context,
        GetClientHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.TeamMemberId(context.User),
                clientId,
                cancellationToken)));
protectedApi.MapPost(
    "/clients/{clientId:guid}/onboarding/{taskId:guid}/complete",
    async (
        Guid clientId,
        Guid taskId,
        HttpContext context,
        CompleteOnboardingTaskHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                new CompleteOnboardingTaskCommand(
                    CurrentUser.TeamMemberId(context.User),
                    clientId,
                    taskId),
                cancellationToken)));
protectedApi.MapPost(
    "/clients/{clientId:guid}/contacts",
    async (
        Guid clientId,
        HttpContext context,
        AddClientContactRequest request,
        AddClientContactHandler handler,
        CancellationToken cancellationToken) =>
    {
        var result = await handler.HandleAsync(
            new AddClientContactCommand(
                CurrentUser.TeamMemberId(context.User),
                clientId,
                request.FullName,
                request.Email,
                request.Phone,
                request.Role),
            cancellationToken);
        var contact = result.Contacts.Single(
            item => string.Equals(
                item.Email,
                request.Email.Trim(),
                StringComparison.OrdinalIgnoreCase));
        return Results.Created(
            $"/api/v1/clients/{clientId}/contacts/{contact.Id}",
            result);
    });
protectedApi.MapPost(
    "/clients/{clientId:guid}/contacts/{contactId:guid}/portal-invitations",
    async (
        Guid clientId,
        Guid contactId,
        HttpContext context,
        IssuePortalInvitationHandler handler,
        CancellationToken cancellationToken) =>
    {
        var result = await handler.HandleAsync(
            new IssuePortalInvitationCommand(
                CurrentUser.TeamMemberId(context.User),
                clientId,
                contactId),
            cancellationToken);
        return Results.Created(
            $"/api/v1/clients/{clientId}/contacts/{contactId}/portal-invitations/{result.InvitationId}",
            result);
    });
protectedApi.MapGet(
    "/clients/{clientId:guid}/audit",
    async (
        Guid clientId,
        HttpContext context,
        ListClientAuditHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.TeamMemberId(context.User),
                clientId,
                cancellationToken)));
protectedApi.MapGet(
    "/clients/{clientId:guid}/requests",
    async (
        Guid clientId,
        HttpContext context,
        ListClientServiceRequestsHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.TeamMemberId(context.User),
                clientId,
                cancellationToken)));
protectedApi.MapGet(
    "/clients/{clientId:guid}/documents",
    async (
        Guid clientId,
        HttpContext context,
        ListClientDocumentsHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.TeamMemberId(context.User),
                clientId,
                cancellationToken)));
protectedApi.MapPost(
    "/clients/{clientId:guid}/requests/{requestId:guid}/triage",
    async (
        Guid clientId,
        Guid requestId,
        HttpContext context,
        TriageServiceRequestRequest request,
        TriageServiceRequestHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                new TriageServiceRequestCommand(
                    CurrentUser.TeamMemberId(context.User),
                    clientId,
                    requestId,
                    request.Status,
                    request.Priority,
                    request.DueDate),
                cancellationToken)));
protectedApi.MapPost(
    "/clients/{clientId:guid}/requests/{requestId:guid}/comments",
    async (
        Guid clientId,
        Guid requestId,
        HttpContext context,
        AddServiceRequestCommentRequest request,
        AddOfficeRequestCommentHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                new AddOfficeRequestCommentCommand(
                    CurrentUser.TeamMemberId(context.User),
                    clientId,
                    requestId,
                    request.Message,
                    request.MentionedTeamMemberId),
                cancellationToken)));
protectedApi.MapPost(
    "/clients/{clientId:guid}/requests/{requestId:guid}/approval-requests",
    async (
        Guid clientId,
        Guid requestId,
        HttpContext context,
        RequestServiceRequestApprovalRequest request,
        RequestServiceRequestApprovalHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                new RequestServiceRequestApprovalCommand(
                    CurrentUser.TeamMemberId(context.User),
                    clientId,
                    requestId,
                    request.Message),
                cancellationToken)));
protectedApi.MapPost(
    "/clients/{clientId:guid}/requests/{requestId:guid}/documents/{documentId:guid}",
    async (
        Guid clientId,
        Guid requestId,
        Guid documentId,
        HttpContext context,
        LinkRequestDocumentRequest request,
        LinkRequestDocumentHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.LinkOfficeAsync(
                new LinkOfficeRequestDocumentCommand(
                    CurrentUser.TeamMemberId(context.User),
                    clientId,
                    requestId,
                    documentId,
                    request.Role),
                cancellationToken)));
protectedApi.MapDelete(
    "/clients/{clientId:guid}/requests/{requestId:guid}/documents/{documentId:guid}",
    async (
        Guid clientId,
        Guid requestId,
        Guid documentId,
        HttpContext context,
        LinkRequestDocumentHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.UnlinkOfficeAsync(
                new UnlinkOfficeRequestDocumentCommand(
                    CurrentUser.TeamMemberId(context.User),
                    clientId,
                    requestId,
                    documentId),
                cancellationToken)));

api.MapGet(
    "/portal/dashboard",
    async (
        HttpContext context,
        GetPortalDashboardHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.ClientId(context.User),
                CurrentUser.ClientContactId(context.User),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");
api.MapGet(
    "/portal/client",
    async (
        HttpContext context,
        GetPortalClientHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.ClientId(context.User),
                CurrentUser.ClientContactId(context.User),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");
api.MapGet(
    "/portal/requests",
    async (
        HttpContext context,
        ListPortalServiceRequestsHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.ClientId(context.User),
                CurrentUser.ClientContactId(context.User),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");
api.MapGet(
    "/portal/documents",
    async (
        HttpContext context,
        ListPortalDocumentsHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                CurrentUser.ClientId(context.User),
                CurrentUser.ClientContactId(context.User),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");
api.MapPost(
    "/portal/requests",
    async (
        HttpContext context,
        OpenServiceRequestRequest request,
        OpenServiceRequestHandler handler,
        CancellationToken cancellationToken) =>
    {
        var result = await handler.HandleAsync(
            new OpenServiceRequestCommand(
                CurrentUser.ClientId(context.User),
                CurrentUser.ClientContactId(context.User),
                request.Type,
                request.Priority,
                request.Title,
                request.Description),
            cancellationToken);
        return Results.Created($"/api/v1/portal/requests/{result.Id}", result);
    })
    .RequireAuthorization("ClientPortal");
api.MapPost(
    "/portal/requests/{requestId:guid}/comments",
    async (
        Guid requestId,
        HttpContext context,
        AddServiceRequestCommentRequest request,
        AddPortalRequestCommentHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                new AddPortalRequestCommentCommand(
                    CurrentUser.ClientId(context.User),
                    CurrentUser.ClientContactId(context.User),
                    requestId,
                    request.Message),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");
api.MapPost(
    "/portal/requests/{requestId:guid}/approval-decisions",
    async (
        Guid requestId,
        HttpContext context,
        DecideServiceRequestApprovalRequest request,
        DecideServiceRequestApprovalHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.HandleAsync(
                new DecideServiceRequestApprovalCommand(
                    CurrentUser.ClientId(context.User),
                    CurrentUser.ClientContactId(context.User),
                    requestId,
                    request.Approved,
                    request.Message),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");
api.MapPost(
    "/portal/requests/{requestId:guid}/documents/{documentId:guid}",
    async (
        Guid requestId,
        Guid documentId,
        HttpContext context,
        LinkRequestDocumentHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.LinkPortalAsync(
                new LinkPortalRequestDocumentCommand(
                    CurrentUser.ClientId(context.User),
                    CurrentUser.ClientContactId(context.User),
                    requestId,
                    documentId),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");
api.MapDelete(
    "/portal/requests/{requestId:guid}/documents/{documentId:guid}",
    async (
        Guid requestId,
        Guid documentId,
        HttpContext context,
        LinkRequestDocumentHandler handler,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await handler.UnlinkPortalAsync(
                new UnlinkPortalRequestDocumentCommand(
                    CurrentUser.ClientId(context.User),
                    CurrentUser.ClientContactId(context.User),
                    requestId,
                    documentId),
                cancellationToken)))
    .RequireAuthorization("ClientPortal");

app.Run();

public partial class Program;

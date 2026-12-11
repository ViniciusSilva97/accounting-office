using AccountingOffice.Api.Contracts;
using AccountingOffice.Api.Security;
using AccountingOffice.Application.Clients;
using AccountingOffice.Application.Documents;
using AccountingOffice.Application.Notifications;
using AccountingOffice.Application.Portal;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace AccountingOffice.Api.Endpoints;

public static class OfficeApiEndpoints
{
    public static IEndpointRouteBuilder MapOfficeApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1");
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
                PortalFileAccess filesAccess,
                CancellationToken cancellationToken) =>
            {
                var result = await handler.HandleAsync(CurrentUser.ClientId(context.User),
                    CurrentUser.ClientContactId(context.User), cancellationToken);
                if (!await filesAccess.CanReadAsync(context.User, cancellationToken))
                {
                    result = result with
                    {
                        DocumentsInProgress = 0,
                        DeliveredDocuments = 0,
                        Documents = [],
                        Requests = result.Requests.Select(PortalFileAccess.WithoutDocumentMetadata).ToArray(),
                    };
                }

                return Results.Ok(result);
            })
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
                PortalFileAccess filesAccess,
                PortalRequestAccess requestAccess,
                CancellationToken cancellationToken) =>
            {
                await requestAccess.RequireAsync(context.User, cancellationToken);
                var result = await handler.HandleAsync(CurrentUser.ClientId(context.User),
                    CurrentUser.ClientContactId(context.User), cancellationToken);
                if (!await filesAccess.CanReadAsync(context.User, cancellationToken))
                {
                    result = result.Select(PortalFileAccess.WithoutDocumentMetadata).ToArray();
                }

                return Results.Ok(result);
            })
            .RequireAuthorization("ClientPortal");
        api.MapGet(
            "/portal/documents",
            async (
                HttpContext context,
                ListPortalDocumentsHandler handler,
                PortalFileAccess filesAccess,
                CancellationToken cancellationToken) =>
            {
                await filesAccess.RequireReadingAsync(context.User, cancellationToken);
                return Results.Ok(await handler.HandleAsync(CurrentUser.ClientId(context.User),
                    CurrentUser.ClientContactId(context.User), cancellationToken));
            })
            .RequireAuthorization("ClientPortal");
        api.MapPost(
            "/portal/requests",
            async (
                HttpContext context,
                OpenServiceRequestRequest request,
                OpenServiceRequestHandler handler,
                PortalRequestAccess requestAccess,
                CancellationToken cancellationToken) =>
            {
                await requestAccess.RequireAsync(context.User, cancellationToken);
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
                PortalFileAccess filesAccess,
                PortalRequestAccess requestAccess,
                CancellationToken cancellationToken) =>
            {
                await requestAccess.RequireAsync(context.User, cancellationToken);
                var result = await handler.HandleAsync(
                    new AddPortalRequestCommentCommand(
                        CurrentUser.ClientId(context.User),
                        CurrentUser.ClientContactId(context.User),
                        requestId,
                        request.Message),
                    cancellationToken);
                return Results.Ok(await filesAccess.CanReadAsync(context.User, cancellationToken)
                    ? result
                    : PortalFileAccess.WithoutDocumentMetadata(result));
            })
            .RequireAuthorization("ClientPortal");
        api.MapPost(
            "/portal/requests/{requestId:guid}/approval-decisions",
            async (
                Guid requestId,
                HttpContext context,
                DecideServiceRequestApprovalRequest request,
                DecideServiceRequestApprovalHandler handler,
                PortalFileAccess filesAccess,
                PortalRequestAccess requestAccess,
                CancellationToken cancellationToken) =>
            {
                await requestAccess.RequireAsync(context.User, cancellationToken);
                var result = await handler.HandleAsync(
                    new DecideServiceRequestApprovalCommand(
                        CurrentUser.ClientId(context.User),
                        CurrentUser.ClientContactId(context.User),
                        requestId,
                        request.Approved,
                        request.Message),
                    cancellationToken);
                return Results.Ok(await filesAccess.CanReadAsync(context.User, cancellationToken)
                    ? result
                    : PortalFileAccess.WithoutDocumentMetadata(result));
            })
            .RequireAuthorization("ClientPortal");
        api.MapPost(
            "/portal/requests/{requestId:guid}/documents/{documentId:guid}",
            async (
                Guid requestId,
                Guid documentId,
                HttpContext context,
                LinkRequestDocumentHandler handler,
                PortalFileAccess filesAccess,
                PortalRequestAccess requestAccess,
                CancellationToken cancellationToken) =>
            {
                await requestAccess.RequireAsync(context.User, cancellationToken);
                await filesAccess.RequireReadingAsync(context.User, cancellationToken);
                return Results.Ok(await handler.LinkPortalAsync(
                    new LinkPortalRequestDocumentCommand(
                        CurrentUser.ClientId(context.User),
                        CurrentUser.ClientContactId(context.User),
                        requestId,
                        documentId),
                    cancellationToken));
            })
            .RequireAuthorization("ClientPortal");
        api.MapDelete(
            "/portal/requests/{requestId:guid}/documents/{documentId:guid}",
            async (
                Guid requestId,
                Guid documentId,
                HttpContext context,
                LinkRequestDocumentHandler handler,
                PortalFileAccess filesAccess,
                PortalRequestAccess requestAccess,
                CancellationToken cancellationToken) =>
            {
                await requestAccess.RequireAsync(context.User, cancellationToken);
                await filesAccess.RequireReadingAsync(context.User, cancellationToken);
                return Results.Ok(await handler.UnlinkPortalAsync(
                    new UnlinkPortalRequestDocumentCommand(
                        CurrentUser.ClientId(context.User),
                        CurrentUser.ClientContactId(context.User),
                        requestId,
                        documentId),
                    cancellationToken));
            })
            .RequireAuthorization("ClientPortal");
        return endpoints;
    }
}

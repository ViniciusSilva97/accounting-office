using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Application.Notifications;

public sealed class GetOperationsDashboardHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IClientDocumentRepository documents,
    IBusinessFileRepository businessFiles,
    IInternalNotificationRepository notifications,
    ListInternalNotificationsHandler listNotifications,
    IApplicationClock clock)
{
    private static readonly TimeSpan QueuedStaleAfter = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ProcessingStaleAfter = TimeSpan.FromMinutes(30);

    public async Task<OperationsDashboardSnapshot> HandleAsync(
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        if (!actor.IsActive)
        {
            throw new DomainAuthorizationException("O usuário está inativo.");
        }

        var accessible = await clients.ListAccessibleAsync(
            actor.OfficeId,
            actor.Id,
            actor.Role == TeamRole.Admin,
            cancellationToken);
        var clientIds = accessible.Select(client => client.Id).ToArray();
        var names = accessible.ToDictionary(
            client => client.Id,
            client => string.IsNullOrWhiteSpace(client.TradeName)
                ? client.LegalName
                : client.TradeName);
        var requestItems = await requests.ListByClientIdsAsync(clientIds, cancellationToken);
        var documentItems = await documents.ListByClientIdsAsync(clientIds, cancellationToken);
        var businessFileItems = await businessFiles.ListByClientIdsAsync(
            clientIds,
            cancellationToken);
        var today = clock.Today("America/Sao_Paulo");
        var activeRequests = requestItems
            .Where(request => request.Status is not ServiceRequestStatus.Resolved
                and not ServiceRequestStatus.Cancelled)
            .ToArray();
        var pendingDocuments = documentItems
            .Where(document => document.Status != ClientDocumentStatus.Delivered)
            .ToArray();
        var operationalBusinessFiles = businessFileItems
            .Where(file => file.Status is BusinessFileStatus.Queued
                or BusinessFileStatus.Processing
                or BusinessFileStatus.Failed)
            .ToArray();
        var now = clock.UtcNow;
        var staleQueuedFiles = operationalBusinessFiles
            .Where(file => file.Status == BusinessFileStatus.Queued
                && file.UpdatedAt <= now.Subtract(QueuedStaleAfter))
            .ToArray();
        var staleProcessingFiles = operationalBusinessFiles
            .Where(file => file.Status == BusinessFileStatus.Processing
                && file.UpdatedAt <= now.Subtract(ProcessingStaleAfter))
            .ToArray();
        var failedBusinessFiles = operationalBusinessFiles.Count(
            file => file.Status == BusinessFileStatus.Failed);
        var queueHealth = staleQueuedFiles.Length > 0 || staleProcessingFiles.Length > 0
            ? BusinessFileQueueHealth.Stalled
            : failedBusinessFiles > 0
                ? BusinessFileQueueHealth.Attention
                : BusinessFileQueueHealth.Normal;
        var recentNotifications = await listNotifications.HandleAsync(
            actorId,
            8,
            cancellationToken);
        var unread = await notifications.CountUnreadAsync(
            actor.OfficeId,
            actor.Id,
            clientIds,
            cancellationToken);

        return new OperationsDashboardSnapshot(
            unread,
            activeRequests.Length,
            activeRequests.Count(request => request.Status == ServiceRequestStatus.WaitingClient),
            activeRequests.Count(request => request.DueDate is DateOnly dueDate && dueDate < today),
            pendingDocuments.Length,
            operationalBusinessFiles.Count(file => file.Status == BusinessFileStatus.Queued),
            operationalBusinessFiles.Count(file => file.Status == BusinessFileStatus.Processing),
            failedBusinessFiles,
            staleQueuedFiles.Length,
            staleProcessingFiles.Length,
            operationalBusinessFiles
                .Where(file => file.Status == BusinessFileStatus.Queued)
                .Select(file => (DateTimeOffset?)file.UpdatedAt)
                .Min(),
            queueHealth,
            recentNotifications,
            activeRequests
                .OrderByDescending(request => request.DueDate is DateOnly dueDate && dueDate < today)
                .ThenByDescending(request => request.Priority)
                .ThenBy(request => request.DueDate ?? DateOnly.MaxValue)
                .ThenByDescending(request => request.UpdatedAt)
                .Take(10)
                .Select(request => new PendingServiceRequestSnapshot(
                    request.Id,
                    request.ClientId,
                    names[request.ClientId],
                    request.Title,
                    request.Status,
                    request.Priority,
                    request.DueDate,
                    request.DueDate is DateOnly dueDate && dueDate < today,
                    request.UpdatedAt))
                .ToArray(),
            pendingDocuments
                .OrderBy(document => document.Status)
                .ThenByDescending(document => document.UpdatedAt)
                .Take(10)
                .Select(document => new PendingDocumentSnapshot(
                    document.Id,
                    document.ClientId,
                    names[document.ClientId],
                    document.Title,
                    document.Category,
                    document.Status,
                    document.Competence,
                    document.UpdatedAt))
                .ToArray(),
            operationalBusinessFiles
                .OrderByDescending(file => file.Status == BusinessFileStatus.Failed)
                .ThenBy(file => file.Status)
                .ThenByDescending(file => file.UpdatedAt)
                .Take(10)
                .Select(file => new PendingBusinessFileSnapshot(
                    file.Id,
                    file.ClientId,
                    names[file.ClientId],
                    file.OriginalFileName,
                    file.Status,
                    file.Status switch
                    {
                        BusinessFileStatus.Queued =>
                            file.UpdatedAt <= now.Subtract(QueuedStaleAfter),
                        BusinessFileStatus.Processing =>
                            file.UpdatedAt <= now.Subtract(ProcessingStaleAfter),
                        _ => false,
                    },
                    file.Analyses.Count,
                    file.Analyses
                        .OrderByDescending(analysis => analysis.StartedAt)
                        .Select(analysis => analysis.FailureSummary)
                        .FirstOrDefault(summary => !string.IsNullOrWhiteSpace(summary)),
                    file.UpdatedAt))
                .ToArray());
    }
}


using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class OfficePortalRequestSettings(
    AccountingOfficeDbContext db,
    ITeamMemberRepository members,
    IOfficeRepository offices,
    IApplicationClock clock) : IOfficePortalRequestSettings
{
    private enum Setting
    {
        RequestOpening,
        Requests,
        FileUpload,
        Documents,
        Conversations,
        Meetings,
    }

    public async Task<OfficePortalSettingsSnapshot> ReadAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var office = await LoadOfficeAsync(actor.OfficeId, cancellationToken);
        return new OfficePortalSettingsSnapshot(
            office.PortalRequestOpeningEnabled, office.PortalFileUploadEnabled, office.PortalDocumentsEnabled,
            office.PortalConversationsEnabled, office.PortalMeetingsEnabled, office.PortalRequestsEnabled);
    }

    public Task SetOpeningAsync(Guid actorId, bool enabled, CancellationToken cancellationToken) =>
        SetAsync(actorId, Setting.RequestOpening, enabled, cancellationToken);

    public Task SetFileUploadAsync(Guid actorId, bool enabled, CancellationToken cancellationToken) =>
        SetAsync(actorId, Setting.FileUpload, enabled, cancellationToken);

    public Task SetDocumentsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken) =>
        SetAsync(actorId, Setting.Documents, enabled, cancellationToken);

    public Task SetConversationsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken) =>
        SetAsync(actorId, Setting.Conversations, enabled, cancellationToken);

    public Task SetMeetingsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken) =>
        SetAsync(actorId, Setting.Meetings, enabled, cancellationToken);

    public Task SetRequestsAsync(Guid actorId, bool enabled, CancellationToken cancellationToken) =>
        SetAsync(actorId, Setting.Requests, enabled, cancellationToken);

    private async Task SetAsync(Guid actorId, Setting setting, bool enabled, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM offices WHERE "Id" = {actor.OfficeId} FOR UPDATE
            """, cancellationToken);
        var office = await LoadOfficeAsync(actor.OfficeId, cancellationToken);
        var previous = setting switch
        {
            Setting.RequestOpening => office.PortalRequestOpeningEnabled,
            Setting.Requests => office.PortalRequestsEnabled,
            Setting.FileUpload => office.PortalFileUploadEnabled,
            Setting.Documents => office.PortalDocumentsEnabled,
            Setting.Conversations => office.PortalConversationsEnabled,
            Setting.Meetings => office.PortalMeetingsEnabled,
            _ => throw new ArgumentOutOfRangeException(nameof(setting)),
        };
        if (previous != enabled)
        {
            var now = clock.UtcNow;
            string action;
            switch (setting)
            {
                case Setting.RequestOpening:
                    office.SetPortalRequestOpening(enabled, now);
                    action = "office.portal_requests.settings_updated";
                    break;
                case Setting.Requests:
                    office.SetPortalRequests(enabled, now);
                    action = "office.portal_request_visibility.settings_updated";
                    break;
                case Setting.FileUpload:
                    office.SetPortalFileUpload(enabled, now);
                    action = "office.portal_file_upload.settings_updated";
                    break;
                case Setting.Documents:
                    office.SetPortalDocuments(enabled, now);
                    action = "office.portal_documents.settings_updated";
                    break;
                case Setting.Conversations:
                    office.SetPortalConversations(enabled, now);
                    action = "office.portal_conversations.settings_updated";
                    break;
                case Setting.Meetings:
                    office.SetPortalMeetings(enabled, now);
                    action = "office.portal_meetings.settings_updated";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(setting));
            }

            db.AuditEvents.Add(new AuditEvent(office.Id, actor.Id, null, action,
                "Office", office.Id, new { previous, enabled }, now));
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<TeamMember> RequireAdminAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken);
        if (actor is not { IsActive: true, Role: TeamRole.Admin })
        {
            throw new DomainAuthorizationException("Somente administradores podem alterar a configuração do portal.");
        }

        return actor;
    }

    private async Task<Office> LoadOfficeAsync(Guid officeId, CancellationToken cancellationToken) =>
        await offices.GetAsync(officeId, cancellationToken)
        ?? throw new DomainNotFoundException("Escritório não encontrado.");
}

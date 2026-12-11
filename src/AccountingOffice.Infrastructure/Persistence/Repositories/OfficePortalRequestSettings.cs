using System.Text.Json;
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
    private const string ProfileApplied = "office.portal_profile.applied";

    private static readonly Dictionary<string, string> HistoryLabels = new(StringComparer.Ordinal)
    {
        [ProfileApplied] = "Perfil aplicado",
        ["office.portal_requests.settings_updated"] = "Abertura de novas solicitações",
        ["office.portal_request_visibility.settings_updated"] = "Acesso a solicitações",
        ["office.portal_file_upload.settings_updated"] = "Envio de arquivos",
        ["office.portal_documents.settings_updated"] = "Acesso a documentos",
        ["office.portal_conversations.settings_updated"] = "Conversas e chat",
        ["office.portal_meetings.settings_updated"] = "Reuniões",
    };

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
        return Snapshot(office);
    }

    public async Task<OfficePortalSettingsHistory> ReadRecentHistoryAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var office = await LoadOfficeAsync(actor.OfficeId, cancellationToken);
        var actions = HistoryLabels.Keys.ToArray();
        var events = await db.AuditEvents.AsNoTracking()
            .Where(item => item.OfficeId == office.Id && item.ClientId == null
                && item.ObjectType == "Office" && item.ObjectId == office.Id && actions.Contains(item.Action))
            .OrderByDescending(item => item.OccurredAt)
            .ThenByDescending(item => item.Id)
            .Take(20)
            .ToArrayAsync(cancellationToken);
        var names = (await members.ListByOfficeAsync(office.Id, cancellationToken))
            .ToDictionary(member => member.Id, member => member.FullName);
        var entries = events.Select(item => HistoryEntry(item,
            names.GetValueOrDefault(item.ActorId, "Colaborador indisponível"))).ToArray();
        return new OfficePortalSettingsHistory(OfficeTimeZoneResolver.Resolve(office.Timezone), entries);
    }

    private static OfficePortalSettingsHistoryEntry HistoryEntry(AuditEvent item, string actorName)
    {
        var entry = new OfficePortalSettingsHistoryEntry(
            item.OccurredAt, actorName, HistoryLabels[item.Action], null, null, null);
        try
        {
            using var json = JsonDocument.Parse(item.MetadataJson);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return entry;
            }

            if (item.Action == ProfileApplied)
            {
                if (root.TryGetProperty("profile", out var value) && value.ValueKind == JsonValueKind.String
                    && Enum.TryParse<OfficePortalProfile>(value.GetString(), out var profile) && Enum.IsDefined(profile))
                {
                    return entry with { Profile = profile };
                }

                return entry;
            }

            return entry with { Previous = ReadBoolean(root, "previous"), Enabled = ReadBoolean(root, "enabled") };
        }
        catch (JsonException)
        {
            return entry;
        }
    }

    private static bool? ReadBoolean(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is (JsonValueKind.True or JsonValueKind.False)
            ? value.GetBoolean()
            : null;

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

    public async Task ApplyProfileAsync(Guid actorId, OfficePortalProfile profile, string expectedSettings,
        CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var applied = OfficePortalProfiles.SettingsFor(profile);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var office = await LoadForUpdateAsync(actor.OfficeId, cancellationToken);
        await db.Entry(office).ReloadAsync(cancellationToken);
        var previous = Snapshot(office);
        if (!string.Equals(previous.GetRevision(), expectedSettings, StringComparison.Ordinal))
        {
            throw new DomainConflictException("A configuração mudou desde a prévia. Confira o perfil novamente.");
        }

        if (previous != applied)
        {
            var now = clock.UtcNow;
            office.SetPortalRequestOpening(applied.RequestOpeningEnabled, now);
            office.SetPortalRequests(applied.RequestsEnabled, now);
            office.SetPortalFileUpload(applied.FileUploadEnabled, now);
            office.SetPortalDocuments(applied.DocumentsEnabled, now);
            office.SetPortalConversations(applied.ConversationsEnabled, now);
            office.SetPortalMeetings(applied.MeetingsEnabled, now);
            db.AuditEvents.Add(new AuditEvent(office.Id, actor.Id, null, ProfileApplied,
                "Office", office.Id, new { profile = profile.ToString(), previous, applied }, now));
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task SetAsync(Guid actorId, Setting setting, bool enabled, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var office = await LoadForUpdateAsync(actor.OfficeId, cancellationToken);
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

    private async Task<Office> LoadForUpdateAsync(Guid officeId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM offices WHERE "Id" = {officeId} FOR UPDATE
            """, cancellationToken);
        return await LoadOfficeAsync(officeId, cancellationToken);
    }

    private static OfficePortalSettingsSnapshot Snapshot(Office office) => new(
        office.PortalRequestOpeningEnabled, office.PortalFileUploadEnabled, office.PortalDocumentsEnabled,
        office.PortalConversationsEnabled, office.PortalMeetingsEnabled, office.PortalRequestsEnabled);

    private async Task<Office> LoadOfficeAsync(Guid officeId, CancellationToken cancellationToken) =>
        await offices.GetAsync(officeId, cancellationToken)
        ?? throw new DomainNotFoundException("Escritório não encontrado.");
}

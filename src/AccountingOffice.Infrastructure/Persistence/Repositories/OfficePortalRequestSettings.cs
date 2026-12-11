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
    private const string SettingsRestored = "office.portal_settings.restored";

    private static readonly Dictionary<string, string> HistoryLabels = new(StringComparer.Ordinal)
    {
        [ProfileApplied] = "Perfil aplicado",
        [SettingsRestored] = "Configuração anterior restaurada",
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
            item.Id, item.OccurredAt, actorName, HistoryLabels[item.Action], null, null, null, false);
        try
        {
            using var json = JsonDocument.Parse(item.MetadataJson);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return entry;
            }

            if (item.Action is ProfileApplied or SettingsRestored)
            {
                var applied = ReadSnapshot(root, "applied");
                return entry with
                {
                    Profile = applied is null ? null : OfficePortalProfiles.Match(applied),
                    CanRestore = ReadSnapshot(root, "previous") is not null,
                };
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

    private static OfficePortalSettingsSnapshot? ReadSnapshot(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object
            || ReadBoolean(value, nameof(OfficePortalSettingsSnapshot.RequestOpeningEnabled)) is not { } requestOpening
            || ReadBoolean(value, nameof(OfficePortalSettingsSnapshot.FileUploadEnabled)) is not { } fileUpload
            || ReadBoolean(value, nameof(OfficePortalSettingsSnapshot.DocumentsEnabled)) is not { } documents
            || ReadBoolean(value, nameof(OfficePortalSettingsSnapshot.ConversationsEnabled)) is not { } conversations
            || ReadBoolean(value, nameof(OfficePortalSettingsSnapshot.MeetingsEnabled)) is not { } meetings
            || ReadBoolean(value, nameof(OfficePortalSettingsSnapshot.RequestsEnabled)) is not { } requests)
        {
            return null;
        }

        return new OfficePortalSettingsSnapshot(requestOpening, fileUpload, documents, conversations, meetings, requests);
    }

    public async Task<OfficePortalSettingsSnapshot> ReadRestorePreviewAsync(
        Guid actorId, Guid eventId, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        return await LoadRestoreSettingsAsync(actor.OfficeId, eventId, cancellationToken);
    }

    public async Task RestoreAsync(Guid actorId, Guid eventId, string expectedSettings, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var applied = await LoadRestoreSettingsAsync(actor.OfficeId, eventId, cancellationToken);
        await ApplySettingsAsync(actor, applied, expectedSettings, SettingsRestored,
            previous => new { sourceEventId = eventId, previous, applied }, cancellationToken);
    }

    private async Task<OfficePortalSettingsSnapshot> LoadRestoreSettingsAsync(
        Guid officeId, Guid eventId, CancellationToken cancellationToken)
    {
        var item = await db.AuditEvents.AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == eventId && item.OfficeId == officeId && item.ClientId == null
            && item.ObjectType == "Office" && item.ObjectId == officeId
            && (item.Action == ProfileApplied || item.Action == SettingsRestored), cancellationToken)
            ?? throw new DomainNotFoundException("Alteração restaurável não encontrada.");

        try
        {
            using var json = JsonDocument.Parse(item.MetadataJson);
            if (json.RootElement.ValueKind == JsonValueKind.Object
                && ReadSnapshot(json.RootElement, "previous") is { } previous)
            {
                return previous;
            }
        }
        catch (JsonException)
        {
            throw new DomainValidationException("O evento não contém todas as opções anteriores do portal.");
        }

        throw new DomainValidationException("O evento não contém todas as opções anteriores do portal.");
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

    public async Task ApplyProfileAsync(Guid actorId, OfficePortalProfile profile, string expectedSettings,
        CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var applied = OfficePortalProfiles.SettingsFor(profile);
        await ApplySettingsAsync(actor, applied, expectedSettings, ProfileApplied,
            previous => new { profile = profile.ToString(), previous, applied }, cancellationToken);
    }

    private async Task ApplySettingsAsync(TeamMember actor, OfficePortalSettingsSnapshot applied, string expectedSettings,
        string action, Func<OfficePortalSettingsSnapshot, object> metadata, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var office = await LoadForUpdateAsync(actor.OfficeId, cancellationToken);
        await db.Entry(office).ReloadAsync(cancellationToken);
        var previous = Snapshot(office);
        if (!string.Equals(previous.GetRevision(), expectedSettings, StringComparison.Ordinal))
        {
            throw new DomainConflictException("A configuração mudou desde a prévia. Gere uma nova prévia antes de aplicar.");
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
            db.AuditEvents.Add(new AuditEvent(office.Id, actor.Id, null, action,
                "Office", office.Id, metadata(previous), now));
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

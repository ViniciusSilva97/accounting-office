using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Domain.Support;

namespace AccountingOffice.Application.Abstractions;

public interface IClientRepository
{
    Task AddAsync(Client client, CancellationToken cancellationToken);
    Task AddContactAsync(ClientContact contact, CancellationToken cancellationToken);
    Task AddPortalInvitationAsync(
        ClientPortalInvitation invitation,
        CancellationToken cancellationToken);
    Task<Client?> GetAsync(Guid clientId, CancellationToken cancellationToken);
    Task<ClientPortalInvitation?> GetPortalInvitationByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<Client>> ListAccessibleAsync(
        Guid officeId,
        Guid userId,
        bool canAccessEntireOffice,
        CancellationToken cancellationToken);
    Task<bool> TaxIdExistsAsync(
        Guid officeId,
        EntityType entityType,
        string taxId,
        CancellationToken cancellationToken);
}

public interface ITeamMemberRepository
{
    Task<TeamMember?> GetAsync(Guid memberId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TeamMember>> ListByOfficeAsync(
        Guid officeId,
        CancellationToken cancellationToken);
    Task<bool> AnyAsync(CancellationToken cancellationToken);
    Task AddAsync(TeamMember member, CancellationToken cancellationToken);
}

public interface IOfficeRepository
{
    Task AddAsync(Office office, CancellationToken cancellationToken);
    Task<Office?> GetAsync(Guid officeId, CancellationToken cancellationToken);
}

public interface IAuditRepository
{
    Task AddAsync(AuditEvent auditEvent, CancellationToken cancellationToken);
    Task<IReadOnlyList<AuditEvent>> ListByClientAsync(
        Guid officeId,
        Guid clientId,
        CancellationToken cancellationToken);
}

public interface ISecurityAuditRepository
{
    Task AddAsync(SecurityAuditEvent auditEvent, CancellationToken cancellationToken);
}

public interface IServiceRequestRepository
{
    Task AddAsync(ServiceRequest request, CancellationToken cancellationToken);
    void AddActivity(ServiceRequestActivity activity);
    void AddDocumentLink(ServiceRequestDocumentLink link);
    Task<ServiceRequest?> GetAsync(Guid requestId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceRequest>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ServiceRequest>> ListByClientIdsAsync(
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken);
}

public interface ISupportConversationRepository
{
    Task AddAsync(SupportConversation conversation, CancellationToken cancellationToken);
    void AddEntry(SupportConversationEntry entry);
    Task<SupportConversation?> GetAsync(
        Guid conversationId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportConversation>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken);
}

public interface IClientDocumentRepository
{
    Task AddAsync(ClientDocument document, CancellationToken cancellationToken);
    void AddVersion(ClientDocumentVersion version);
    void AddActivity(ClientDocumentActivity activity);
    Task<ClientDocument?> GetAsync(Guid documentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ClientDocument>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ClientDocument>> ListByClientIdsAsync(
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken);
}

public interface IInternalNotificationRepository
{
    Task AddRangeAsync(
        IReadOnlyCollection<InternalNotification> notifications,
        CancellationToken cancellationToken);
    Task<InternalNotification?> GetAsync(
        Guid notificationId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<InternalNotification>> ListRecentAsync(
        Guid officeId,
        Guid recipientId,
        IReadOnlyCollection<Guid> clientIds,
        int limit,
        CancellationToken cancellationToken);
    Task<int> CountUnreadAsync(
        Guid officeId,
        Guid recipientId,
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken);
}

public interface IBusinessFileRepository
{
    Task AddAsync(BusinessFile file, CancellationToken cancellationToken);
    void AddAnalysis(BusinessFileAnalysis analysis);
    void AddFinding(BusinessFileFinding finding);
    void AddArtifact(BusinessFileArtifact artifact);
    void AddReference(BusinessFileReference reference);
    Task<BusinessFile?> GetAsync(Guid fileId, CancellationToken cancellationToken);
    Task<BusinessFile?> GetByHashAsync(
        Guid officeId,
        Guid clientId,
        string sha256,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<BusinessFile>> ListByClientAsync(
        Guid clientId,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<BusinessFile>> ListByClientIdsAsync(
        IReadOnlyCollection<Guid> clientIds,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> ListQueuedIdsAsync(
        int limit,
        CancellationToken cancellationToken);
}

public interface IBusinessFileProcessingLease : IAsyncDisposable
{
}

public interface IBusinessFileProcessingLeaseProvider
{
    Task<IBusinessFileProcessingLease?> TryAcquireAsync(
        Guid fileId,
        CancellationToken cancellationToken);
}

public interface IBusinessFileStorage
{
    Task<StoredBusinessFileData> SaveAsync(
        Stream content,
        string originalFileName,
        string declaredContentType,
        CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);
}

public interface IClientDocumentStorage
{
    Task<StoredClientDocumentData> SaveAsync(
        Stream content,
        string originalFileName,
        string declaredContentType,
        CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);
}

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IIdentityProvisioner
{
    Task CreateAsync(
        Guid teamMemberId,
        Guid officeId,
        string email,
        string fullName,
        TeamRole role,
        string password,
        CancellationToken cancellationToken);
}

public interface IExternalIdentityProvisioner
{
    Task<Guid> CreatePendingMfaAsync(
        Guid invitationId,
        Guid officeId,
        Guid clientId,
        Guid contactId,
        string email,
        string fullName,
        string password,
        CancellationToken cancellationToken);
}


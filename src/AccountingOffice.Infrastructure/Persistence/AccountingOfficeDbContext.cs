using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Search;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Notifications;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Persistence.Protection;
using AccountingOffice.Infrastructure.Search;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence;

public sealed class AccountingOfficeDbContext(DbContextOptions<AccountingOfficeDbContext> options)
    : IdentityUserContext<ApplicationUser, Guid>(options), IUnitOfWork
{
    public DbSet<Office> Offices => Set<Office>();
    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<ClientAssignment> ClientAssignments => Set<ClientAssignment>();
    public DbSet<OnboardingTask> OnboardingTasks => Set<OnboardingTask>();
    public DbSet<ClientContact> ClientContacts => Set<ClientContact>();
    public DbSet<ClientPortalInvitation> ClientPortalInvitations => Set<ClientPortalInvitation>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<SecurityAuditEvent> SecurityAuditEvents => Set<SecurityAuditEvent>();
    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();
    public DbSet<ServiceRequestActivity> ServiceRequestActivities => Set<ServiceRequestActivity>();
    public DbSet<ServiceRequestDocumentLink> ServiceRequestDocumentLinks =>
        Set<ServiceRequestDocumentLink>();
    public DbSet<SupportConversation> SupportConversations => Set<SupportConversation>();
    public DbSet<SupportConversationEntry> SupportConversationEntries =>
        Set<SupportConversationEntry>();
    public DbSet<BusinessFile> BusinessFiles => Set<BusinessFile>();
    public DbSet<BusinessFileAnalysis> BusinessFileAnalyses => Set<BusinessFileAnalysis>();
    public DbSet<BusinessFileFinding> BusinessFileFindings => Set<BusinessFileFinding>();
    public DbSet<BusinessFileArtifact> BusinessFileArtifacts => Set<BusinessFileArtifact>();
    public DbSet<BusinessFileReference> BusinessFileReferences => Set<BusinessFileReference>();
    public DbSet<ClientDocument> ClientDocuments => Set<ClientDocument>();
    public DbSet<ClientDocumentVersion> ClientDocumentVersions => Set<ClientDocumentVersion>();
    public DbSet<ClientDocumentActivity> ClientDocumentActivities => Set<ClientDocumentActivity>();
    public DbSet<InternalNotification> InternalNotifications => Set<InternalNotification>();
    public DbSet<SearchIndexOutboxMessage> SearchIndexOutboxMessages =>
        Set<SearchIndexOutboxMessage>();

    public DbSet<BrowserPushSubscription> BrowserPushSubscriptions => Set<BrowserPushSubscription>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.ReplaceService<IMigrationsIdGenerator, CompatibleMigrationsIdGenerator>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("identity_user_claims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("identity_user_logins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("identity_user_tokens");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AccountingOfficeDbContext).Assembly,
            type => type.Namespace == "AccountingOffice.Infrastructure.Persistence.Configurations");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnqueueSearchChanges();
        HistoryProtections.ProtectClientAssignments(ChangeTracker);
        HistoryProtections.ProtectAuditEvents(ChangeTracker);
        HistoryProtections.ProtectAppointments(ChangeTracker);
        HistoryProtections.ProtectAppointmentParticipants(ChangeTracker);
        HistoryProtections.ProtectRecordingConsents(ChangeTracker);
        HistoryProtections.ProtectRecordingCaptures(ChangeTracker);
        HistoryProtections.ProtectRecordingFinalizations(ChangeTracker);
        HistoryProtections.ProtectRecordingAccess(ChangeTracker);
        HistoryProtections.ProtectRecordingRemovals(ChangeTracker);
        HistoryProtections.ProtectFiscalDelayJustifications(ChangeTracker);
        HistoryProtections.ProtectFiscalChecklistRevisions(ChangeTracker);
        HistoryProtections.ProtectFiscalTemplateRevisions(ChangeTracker);
        HistoryProtections.ProtectFiscalRecurrenceRuns(ChangeTracker);
        HistoryProtections.ProtectFiscalAutomationApprovals(ChangeTracker);
        HistoryProtections.ProtectFiscalAutomation(ChangeTracker);
        HistoryProtections.ProtectFiscalObligations(ChangeTracker);
        HistoryProtections.ProtectFiscalRoutineDependencies(ChangeTracker);
        HistoryProtections.ProtectFiscalRoutineSlas(ChangeTracker);
        HistoryProtections.ProtectFiscalRoutineEvidence(ChangeTracker);
        HistoryProtections.ProtectSecurityAuditEvents(ChangeTracker);
        HistoryProtections.ProtectServiceRequestActivities(ChangeTracker);
        HistoryProtections.ProtectServiceRequestDocumentLinks(ChangeTracker);
        HistoryProtections.ProtectSupportConversationEntries(ChangeTracker);
        HistoryProtections.ProtectClientDocumentHistory(ChangeTracker);
        HistoryProtections.ProtectBusinessFileHistory(ChangeTracker);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnqueueSearchChanges();
        HistoryProtections.ProtectClientAssignments(ChangeTracker);
        HistoryProtections.ProtectAuditEvents(ChangeTracker);
        HistoryProtections.ProtectAppointments(ChangeTracker);
        HistoryProtections.ProtectAppointmentParticipants(ChangeTracker);
        HistoryProtections.ProtectRecordingConsents(ChangeTracker);
        HistoryProtections.ProtectRecordingCaptures(ChangeTracker);
        HistoryProtections.ProtectRecordingFinalizations(ChangeTracker);
        HistoryProtections.ProtectRecordingAccess(ChangeTracker);
        HistoryProtections.ProtectRecordingRemovals(ChangeTracker);
        HistoryProtections.ProtectFiscalDelayJustifications(ChangeTracker);
        HistoryProtections.ProtectFiscalChecklistRevisions(ChangeTracker);
        HistoryProtections.ProtectFiscalTemplateRevisions(ChangeTracker);
        HistoryProtections.ProtectFiscalRecurrenceRuns(ChangeTracker);
        HistoryProtections.ProtectFiscalAutomationApprovals(ChangeTracker);
        HistoryProtections.ProtectFiscalAutomation(ChangeTracker);
        HistoryProtections.ProtectFiscalObligations(ChangeTracker);
        HistoryProtections.ProtectFiscalRoutineDependencies(ChangeTracker);
        HistoryProtections.ProtectFiscalRoutineSlas(ChangeTracker);
        HistoryProtections.ProtectFiscalRoutineEvidence(ChangeTracker);
        HistoryProtections.ProtectSecurityAuditEvents(ChangeTracker);
        HistoryProtections.ProtectServiceRequestActivities(ChangeTracker);
        HistoryProtections.ProtectServiceRequestDocumentLinks(ChangeTracker);
        HistoryProtections.ProtectSupportConversationEntries(ChangeTracker);
        HistoryProtections.ProtectClientDocumentHistory(ChangeTracker);
        HistoryProtections.ProtectBusinessFileHistory(ChangeTracker);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception) when (exception.Entries.Any(entry => entry.Entity is ServiceRequest))
        {
            throw new AccountingOffice.Domain.Common.DomainConflictException(
                "A solicitação foi alterada durante a operação. Confira o estado atual e tente novamente.");
        }
    }

    private void EnqueueSearchChanges()
    {
        var references = ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity switch
            {
                Client client => new SearchEntityReference(SearchEntityType.Client, client.Id),
                ServiceRequest request => new SearchEntityReference(
                    SearchEntityType.ServiceRequest,
                    request.Id),
                ClientDocument document => new SearchEntityReference(
                    SearchEntityType.ClientDocument,
                    document.Id),
                ClientDocumentVersion version => new SearchEntityReference(
                    SearchEntityType.ClientDocument,
                    version.DocumentId),
                BusinessFile file => new SearchEntityReference(
                    SearchEntityType.BusinessFile,
                    file.Id),
                _ => null,
            })
            .Where(reference => reference is not null)
            .Cast<SearchEntityReference>()
            .Distinct()
            .ToArray();

        if (references.Length == 0)
        {
            return;
        }

        var existing = ChangeTracker.Entries<SearchIndexOutboxMessage>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => new SearchEntityReference(
                entry.Entity.EntityType,
                entry.Entity.EntityId))
            .ToHashSet();
        var now = DateTimeOffset.UtcNow;
        foreach (var reference in references.Where(reference => !existing.Contains(reference)))
        {
            SearchIndexOutboxMessages.Add(
                SearchIndexOutboxMessage.Create(
                    reference.EntityType,
                    reference.EntityId,
                    now));
        }
    }

}





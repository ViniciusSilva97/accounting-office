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
using AccountingOffice.Domain.Routines;
using AccountingOffice.Domain.Support;
using AccountingOffice.Infrastructure.Identity;
using AccountingOffice.Infrastructure.Search;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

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
        ConfigureIdentity(modelBuilder);
        var read = modelBuilder.Entity<PortalMessageRead>();
        read.ToTable("portal_message_reads");
        read.HasKey(item => new { item.UserId, item.EntryId });
        read.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
        read.HasOne<SupportConversationEntry>().WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
        var receipt = modelBuilder.Entity<LiveMessageReceipt>();
        receipt.ToTable("live_message_receipts");
        receipt.HasKey(item => item.Id);
        receipt.Property(item => item.MessageHash).HasMaxLength(64).IsRequired();
        receipt.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
        var push = modelBuilder.Entity<BrowserPushSubscription>();
        push.ToTable("browser_push_subscriptions");
        push.HasKey(item => item.Id);
        push.Property(item => item.EndpointHash).HasMaxLength(64).IsRequired();
        push.Property(item => item.ProtectedData).IsRequired();
        push.HasIndex(item => item.EndpointHash).IsUnique();
        push.HasIndex(item => item.NextAttemptAt);
        push.HasIndex(item => item.UserId);
        push.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
        var routine = modelBuilder.Entity<FiscalRoutine>();
        routine.ToTable("fiscal_routines");
        routine.HasKey(item => item.Id);
        routine.Property(item => item.ReviewTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        routine.Property(item => item.PendingTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        routine.Property(item => item.ReleaseTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        routine.HasIndex(item => new { item.OfficeId, item.ClientId, item.Period }).IsUnique();
        routine.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId).OnDelete(DeleteBehavior.Restrict);
        routine.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId).OnDelete(DeleteBehavior.Restrict);
        routine.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssigneeId).OnDelete(DeleteBehavior.Restrict);
        var evidence = modelBuilder.Entity<FiscalRoutineEvidence>();
        evidence.ToTable("fiscal_routine_evidence");
        evidence.HasKey(item => item.Id);
        evidence.HasIndex(item => new { item.RoutineId, item.VersionId }).IsUnique().HasFilter("\"RemovedAt\" IS NULL");
        evidence.HasIndex(item => new { item.RoutineId, item.RecordedAt, item.Id });
        evidence.HasOne<FiscalRoutine>().WithMany().HasForeignKey(item => item.RoutineId).OnDelete(DeleteBehavior.Restrict);
        evidence.HasOne<ClientDocumentVersion>().WithMany().HasForeignKey(item => item.VersionId).OnDelete(DeleteBehavior.Restrict);
        evidence.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
        evidence.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RemovedById).OnDelete(DeleteBehavior.Restrict);
        var pending = modelBuilder.Entity<FiscalPendingItem>();
        pending.ToTable("fiscal_pending_items");
        pending.HasKey(item => item.Id);
        pending.Property(item => item.Title).HasMaxLength(FiscalPendingItem.MaxTitleLength).IsRequired();
        pending.HasOne<FiscalRoutine>().WithMany().HasForeignKey(item => item.RoutineId).OnDelete(DeleteBehavior.Restrict);
        var justification = modelBuilder.Entity<FiscalDelayJustification>();
        justification.ToTable("fiscal_delay_justifications");
        justification.HasKey(item => item.Id);
        justification.Property(item => item.Reason).HasMaxLength(FiscalDelayJustification.MaxReasonLength).IsRequired();
        justification.HasIndex(item => new { item.RoutineId, item.RecordedAt, item.Id });
        justification.HasOne<FiscalRoutine>().WithMany().HasForeignKey(item => item.RoutineId).OnDelete(DeleteBehavior.Restrict);
        justification.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
        ConfigureOffice(modelBuilder);
        ConfigureTeamMember(modelBuilder);
        ConfigureClient(modelBuilder);
        ConfigureClientAssignment(modelBuilder);
        ConfigureOnboardingTask(modelBuilder);
        ConfigureClientContact(modelBuilder);
        ConfigureClientPortalInvitation(modelBuilder);
        ConfigureAuditEvent(modelBuilder);
        ConfigureSecurityAuditEvent(modelBuilder);
        ConfigureServiceRequest(modelBuilder);
        ConfigureServiceRequestActivity(modelBuilder);
        ConfigureServiceRequestDocumentLink(modelBuilder);
        ConfigureSupportConversation(modelBuilder);
        ConfigureSupportConversationEntry(modelBuilder);
        ConfigureBusinessFile(modelBuilder);
        ConfigureBusinessFileAnalysis(modelBuilder);
        ConfigureBusinessFileFinding(modelBuilder);
        ConfigureBusinessFileArtifact(modelBuilder);
        ConfigureBusinessFileReference(modelBuilder);
        ConfigureClientDocument(modelBuilder);
        ConfigureClientDocumentVersion(modelBuilder);
        ConfigureClientDocumentActivity(modelBuilder);
        ConfigureInternalNotification(modelBuilder);
        ConfigureSearchIndexOutbox(modelBuilder);
    }

    private static void ConfigureIdentity(ModelBuilder modelBuilder)
    {
        var user = modelBuilder.Entity<ApplicationUser>();
        user.ToTable("identity_users");
        user.Property(item => item.FullName).HasMaxLength(180).IsRequired();
        user.Property(item => item.Role).HasConversion<string>().HasMaxLength(20);
        user.Property(item => item.UserKind).HasConversion<string>().HasMaxLength(20).IsRequired();
        user.HasIndex(item => item.TeamMemberId).IsUnique()
            .HasFilter("\"TeamMemberId\" IS NOT NULL");
        user.HasIndex(item => item.ClientContactId).IsUnique()
            .HasFilter("\"ClientContactId\" IS NOT NULL");
        user.HasIndex(item => item.PortalInvitationId).IsUnique()
            .HasFilter("\"PortalInvitationId\" IS NOT NULL");
        user.HasIndex(item => item.ClientId);
        user.HasOne<TeamMember>().WithOne().HasForeignKey<ApplicationUser>(item => item.TeamMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        user.HasOne<ClientContact>().WithOne()
            .HasForeignKey<ApplicationUser>(item => item.ClientContactId)
            .OnDelete(DeleteBehavior.Restrict);
        user.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        user.HasOne<ClientPortalInvitation>().WithOne()
            .HasForeignKey<ApplicationUser>(item => item.PortalInvitationId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("identity_user_claims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("identity_user_logins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("identity_user_tokens");
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnqueueSearchChanges();
        ProtectClientAssignments();
        ProtectAuditEvents();
        ProtectFiscalDelayJustifications();
        ProtectFiscalRoutineEvidence();
        ProtectSecurityAuditEvents();
        ProtectServiceRequestActivities();
        ProtectServiceRequestDocumentLinks();
        ProtectSupportConversationEntries();
        ProtectClientDocumentHistory();
        ProtectBusinessFileHistory();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnqueueSearchChanges();
        ProtectClientAssignments();
        ProtectAuditEvents();
        ProtectFiscalDelayJustifications();
        ProtectFiscalRoutineEvidence();
        ProtectSecurityAuditEvents();
        ProtectServiceRequestActivities();
        ProtectServiceRequestDocumentLinks();
        ProtectSupportConversationEntries();
        ProtectClientDocumentHistory();
        ProtectBusinessFileHistory();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        await SaveChangesAsync(cancellationToken);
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

    private void ProtectFiscalRoutineEvidence()
    {
        var invalid = ChangeTracker.Entries<FiscalRoutineEvidence>().Any(entry =>
            entry.State == EntityState.Deleted || (entry.State == EntityState.Modified &&
                (entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(FiscalRoutineEvidence.RemovedAt)) is not null
                || entry.OriginalValues.GetValue<Guid?>(nameof(FiscalRoutineEvidence.RemovedById)) is not null
                || entry.CurrentValues.GetValue<DateTimeOffset?>(nameof(FiscalRoutineEvidence.RemovedAt)) is null
                || entry.CurrentValues.GetValue<Guid?>(nameof(FiscalRoutineEvidence.RemovedById)) is null
                || entry.Properties.Any(property => property.IsModified && property.Metadata.Name
                    is not (nameof(FiscalRoutineEvidence.RemovedAt) or nameof(FiscalRoutineEvidence.RemovedById))))));
        if (invalid) throw new InvalidOperationException("O histórico de evidências não pode ser alterado ou excluído.");
    }

    private void ProtectFiscalDelayJustifications()
    {
        if (ChangeTracker.Entries<FiscalDelayJustification>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("As justificativas de atraso são registros imutáveis.");
    }

    private void ProtectClientAssignments()
    {
        var invalid = ChangeTracker.Entries<ClientAssignment>().Any(entry =>
            entry.State == EntityState.Deleted ||
            (entry.State == EntityState.Modified &&
                (entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(ClientAssignment.RevokedAt)) is not null
                 || entry.CurrentValues.GetValue<DateTimeOffset?>(nameof(ClientAssignment.RevokedAt)) is null
                 || entry.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(ClientAssignment.RevokedAt)))));
        if (invalid) throw new InvalidOperationException("O histórico de atribuições não pode ser alterado ou excluído.");
    }

    private void ProtectAuditEvents()
    {
        var invalidEntry = ChangeTracker.Entries<AuditEvent>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "Eventos de auditoria não podem ser alterados ou excluídos.");
        }
    }

    private void ProtectServiceRequestActivities()
    {
        var invalidEntry = ChangeTracker.Entries<ServiceRequestActivity>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "O histórico de solicitações não pode ser alterado ou excluído.");
        }
    }

    private void ProtectServiceRequestDocumentLinks()
    {
        var invalidEntry = ChangeTracker.Entries<ServiceRequestDocumentLink>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && !IsValidDocumentUnlink(entry)));
        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "O histórico de vínculos entre solicitações e documentos não pode ser alterado ou excluído.");
        }
    }

    private void ProtectSupportConversationEntries()
    {
        var invalidEntry = ChangeTracker.Entries<SupportConversationEntry>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "O histórico de atendimentos não pode ser alterado ou excluído.");
        }
    }

    private static bool IsValidDocumentUnlink(
        Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<ServiceRequestDocumentLink> entry)
    {
        if (entry.OriginalValues.GetValue<DateTimeOffset?>(nameof(ServiceRequestDocumentLink.UnlinkedAt))
                is not null
            || entry.CurrentValues.GetValue<DateTimeOffset?>(nameof(ServiceRequestDocumentLink.UnlinkedAt))
                is null)
        {
            return false;
        }

        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(ServiceRequestDocumentLink.UnlinkedAt),
            nameof(ServiceRequestDocumentLink.UnlinkedByKind),
            nameof(ServiceRequestDocumentLink.UnlinkedByActorId),
        };
        return entry.Properties.All(property => !property.IsModified || allowed.Contains(property.Metadata.Name));
    }

    private void ProtectSecurityAuditEvents()
    {
        var invalidEntry = ChangeTracker.Entries<SecurityAuditEvent>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (invalidEntry is not null)
        {
            throw new InvalidOperationException(
                "Eventos de segurança não podem ser alterados ou excluídos.");
        }
    }

    private void ProtectClientDocumentHistory()
    {
        var invalidVersion = ChangeTracker.Entries<ClientDocumentVersion>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        var invalidActivity = ChangeTracker.Entries<ClientDocumentActivity>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);
        if (invalidVersion is not null || invalidActivity is not null)
        {
            throw new InvalidOperationException(
                "Versões e histórico de documentos não podem ser alterados ou excluídos.");
        }
    }

    private void ProtectBusinessFileHistory()
    {
        var invalidFile = ChangeTracker.Entries<BusinessFile>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && new[]
                    {
                        nameof(BusinessFile.OfficeId),
                        nameof(BusinessFile.ClientId),
                        nameof(BusinessFile.UploadedByKind),
                        nameof(BusinessFile.UploadedById),
                        nameof(BusinessFile.StorageKey),
                        nameof(BusinessFile.OriginalFileName),
                        nameof(BusinessFile.ContentType),
                        nameof(BusinessFile.SizeBytes),
                        nameof(BusinessFile.Sha256),
                        nameof(BusinessFile.CreatedAt),
                    }.Any(property =>
                    {
                        var propertyEntry = entry.Property(property);
                        return propertyEntry.IsModified
                            && !object.Equals(
                                propertyEntry.OriginalValue,
                                propertyEntry.CurrentValue);
                    })));
        var invalidFinding = ChangeTracker.Entries<BusinessFileFinding>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && entry.Properties.Any(property =>
                        property.IsModified
                        && !object.Equals(
                            property.OriginalValue,
                            property.CurrentValue))));
        var invalidArtifact = ChangeTracker.Entries<BusinessFileArtifact>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && entry.Properties.Any(property =>
                        property.IsModified
                        && !object.Equals(
                            property.OriginalValue,
                            property.CurrentValue))));
        var invalidReference = ChangeTracker.Entries<BusinessFileReference>()
            .FirstOrDefault(entry =>
                entry.State == EntityState.Deleted
                || (entry.State == EntityState.Modified
                    && entry.Properties.Any(property =>
                        property.IsModified
                        && !object.Equals(
                            property.OriginalValue,
                            property.CurrentValue))));
        if (invalidFile is not null
            || invalidFinding is not null
            || invalidArtifact is not null
            || invalidReference is not null)
        {
            throw new InvalidOperationException(
                "Originais, achados, referências e artefatos de análises não podem ser alterados ou excluídos.");
        }
    }

    private static void ConfigureOffice(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<Office>();
        builder.ToTable("offices");
        builder.Property(item => item.FiscalReviewTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        builder.Property(item => item.FiscalPendingTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        builder.Property(item => item.FiscalReleaseTitle).HasMaxLength(FiscalChecklist.MaxTitleLength).IsRequired();
        builder.HasKey(item => item.Id);
        builder.Property(item => item.LegalName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.TradeName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.TaxId).HasMaxLength(14).IsRequired();
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.Phone).HasMaxLength(30).IsRequired();
        builder.Property(item => item.Timezone).HasMaxLength(64).IsRequired();
        builder.HasIndex(item => item.TaxId).IsUnique();
    }

    private static void ConfigureTeamMember(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<TeamMember>();
        builder.ToTable("team_members");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.FullName).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => item.Email).IsUnique();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureClient(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<Client>();
        builder.ToTable("clients");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.EntityType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.TaxId).HasMaxLength(14).IsRequired();
        builder.Property(item => item.LegalName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.TradeName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ServiceScope).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.Phone).HasMaxLength(30).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => new { item.OfficeId, item.EntityType, item.TaxId }).IsUnique();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Assignments).WithOne().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.OnboardingTasks).WithOne().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Contacts).WithOne().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(item => item.PortalInvitations).WithOne()
            .HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(item => item.Assignments).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.OnboardingTasks).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.Contacts).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.PortalInvitations)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    private static void ConfigureClientAssignment(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ClientAssignment>();
        builder.ToTable("client_assignments");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.AccessLevel).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssignedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.ClientId, item.UserId })
            .IsUnique()
            .HasFilter("\"RevokedAt\" IS NULL");
    }

    private static void ConfigureOnboardingTask(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<OnboardingTask>();
        builder.ToTable("onboarding_tasks");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Code).HasMaxLength(60).IsRequired();
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Description).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssignedTo)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.ClientId, item.Code }).IsUnique();
    }

    private static void ConfigureClientContact(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ClientContact>();
        builder.ToTable("client_contacts");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.FullName).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Email).HasMaxLength(320).IsRequired();
        builder.Property(item => item.Phone).HasMaxLength(30).IsRequired();
        builder.Property(item => item.Role).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.HasIndex(item => new { item.ClientId, item.Email }).IsUnique();
    }

    private static void ConfigureClientPortalInvitation(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ClientPortalInvitation>();
        builder.ToTable("client_portal_invitations");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(item => item.TokenHash).IsUnique();
        builder.HasIndex(item => new { item.ClientId, item.ContactId });
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientContact>().WithMany().HasForeignKey(item => item.ContactId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureAuditEvent(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<AuditEvent>();
        builder.ToTable("audit_events");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Action).HasMaxLength(100).IsRequired();
        builder.Property(item => item.ObjectType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.MetadataJson).HasColumnType("jsonb").IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.OfficeId, item.Action, item.OccurredAt });
        builder.HasIndex(item => new { item.OfficeId, item.ClientId, item.OccurredAt });
    }

    private static void ConfigureSecurityAuditEvent(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<SecurityAuditEvent>();
        builder.ToTable("security_audit_events");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Action).HasMaxLength(100).IsRequired();
        builder.Property(item => item.MetadataJson).HasColumnType("jsonb").IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.OfficeId, item.Action, item.OccurredAt });
        builder.HasIndex(item => new { item.UserId, item.OccurredAt });
    }

    private static void ConfigureServiceRequest(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ServiceRequest>();
        builder.ToTable("service_requests");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.Priority).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.ApprovalStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(4000).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientContact>().WithMany().HasForeignKey(item => item.CreatedByContactId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.AssignedTo)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Activities).WithOne()
            .HasForeignKey(item => item.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Activities)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(item => item.DocumentLinks).WithOne()
            .HasForeignKey(item => item.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.DocumentLinks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.OfficeId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => new { item.ClientId, item.Status, item.UpdatedAt });
    }

    private static void ConfigureServiceRequestActivity(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ServiceRequestActivity>();
        builder.ToTable("service_request_activities");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ActorKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.PreviousStatus)
            .HasConversion<string>().HasMaxLength(20);
        builder.Property(item => item.CurrentStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Message).HasMaxLength(2000);
        builder.HasOne<ClientDocument>().WithMany()
            .HasForeignKey(item => item.RelatedDocumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany()
            .HasForeignKey(item => item.MentionedTeamMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.RequestId, item.OccurredAt });
    }

    private static void ConfigureServiceRequestDocumentLink(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ServiceRequestDocumentLink>();
        builder.ToTable("service_request_document_links");
        builder.HasKey(item => item.Id);
        builder.Ignore(item => item.IsActive);
        builder.Property(item => item.Role)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.LinkedByKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.UnlinkedByKind)
            .HasConversion<string>().HasMaxLength(20);
        builder.HasOne<ClientDocument>().WithMany()
            .HasForeignKey(item => item.DocumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.RequestId, item.DocumentId })
            .IsUnique()
            .HasFilter("\"UnlinkedAt\" IS NULL");
        builder.HasIndex(item => new { item.DocumentId, item.LinkedAt });
    }

    private static void ConfigureSupportConversation(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<SupportConversation>();
        builder.ToTable("support_conversations");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Subject).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Status)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientContact>().WithMany()
            .HasForeignKey(item => item.CreatedByContactId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceRequest>().WithMany()
            .HasForeignKey(item => item.RelatedServiceRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClientDocument>().WithMany()
            .HasForeignKey(item => item.RelatedDocumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany()
            .HasForeignKey(item => item.AssignedToMemberId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Entries).WithOne()
            .HasForeignKey(item => item.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Entries)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.OfficeId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => new { item.ClientId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => item.RelatedServiceRequestId);
        builder.HasIndex(item => item.RelatedDocumentId);
    }

    private static void ConfigureSupportConversationEntry(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<SupportConversationEntry>();
        builder.ToTable("support_conversation_entries");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ActorKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.PreviousStatus)
            .HasConversion<string>().HasMaxLength(20);
        builder.Property(item => item.CurrentStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Message).HasMaxLength(4000);
        builder.HasIndex(item => new { item.ConversationId, item.OccurredAt });
    }

    private static void ConfigureBusinessFile(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<BusinessFile>();
        builder.ToTable("business_files");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.UploadedByKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Status)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.DetectedFormat).HasMaxLength(80);
        builder.Property(item => item.DetectedLayoutVersion).HasMaxLength(40);
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Analyses).WithOne()
            .HasForeignKey(item => item.BusinessFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Analyses)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(item => item.Artifacts).WithOne()
            .HasForeignKey(item => item.BusinessFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Artifacts)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(item => item.References).WithOne()
            .HasForeignKey(item => item.BusinessFileId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.References)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => item.StorageKey).IsUnique();
        builder.HasIndex(item => new { item.OfficeId, item.ClientId, item.Sha256 }).IsUnique();
        builder.HasIndex(item => new { item.ClientId, item.Status, item.UpdatedAt });
    }

    private static void ConfigureBusinessFileAnalysis(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<BusinessFileAnalysis>();
        builder.ToTable("business_file_analyses");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.HandlerName).HasMaxLength(120).IsRequired();
        builder.Property(item => item.HandlerVersion).HasMaxLength(40).IsRequired();
        builder.Property(item => item.Status)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.FailureSummary).HasMaxLength(1000);
        builder.HasMany(item => item.Findings).WithOne()
            .HasForeignKey(item => item.AnalysisId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Findings)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.BusinessFileId, item.StartedAt });
    }

    private static void ConfigureBusinessFileFinding(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<BusinessFileFinding>();
        builder.ToTable("business_file_findings");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Code).HasMaxLength(80).IsRequired();
        builder.Property(item => item.Severity)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.Message).HasMaxLength(2000).IsRequired();
        builder.Property(item => item.Location).HasMaxLength(500);
        builder.Property(item => item.Suggestion).HasMaxLength(2000);
        builder.HasIndex(item => new { item.AnalysisId, item.Severity, item.Code });
    }

    private static void ConfigureBusinessFileArtifact(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<BusinessFileArtifact>();
        builder.ToTable("business_file_artifacts");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.FileName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.Sha256).HasMaxLength(64).IsRequired();
        builder.HasOne<BusinessFileAnalysis>().WithMany()
            .HasForeignKey(item => item.AnalysisId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => item.StorageKey).IsUnique();
        builder.HasIndex(item => new { item.BusinessFileId, item.CreatedAt });
    }

    private static void ConfigureBusinessFileReference(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<BusinessFileReference>();
        builder.ToTable("business_file_references");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Scheme).HasMaxLength(40).IsRequired();
        builder.Property(item => item.ValueHash).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Role)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.HasIndex(item => new
            {
                item.BusinessFileId,
                item.Scheme,
                item.ValueHash,
                item.Role,
            })
            .IsUnique();
        builder.HasIndex(item => new { item.Scheme, item.ValueHash, item.Role });
    }

    private static void ConfigureClientDocument(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ClientDocument>();
        builder.ToTable("client_documents");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Title).HasMaxLength(180).IsRequired();
        builder.Property(item => item.Category).HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(item => item.Versions).WithOne()
            .HasForeignKey(item => item.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(item => item.Activities).WithOne()
            .HasForeignKey(item => item.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(item => item.Versions)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(item => item.Activities)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(item => new { item.OfficeId, item.Status, item.UpdatedAt });
        builder.HasIndex(item => new { item.ClientId, item.Category, item.Competence });
    }

    private static void ConfigureClientDocumentVersion(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ClientDocumentVersion>();
        builder.ToTable("client_document_versions");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(item => item.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(item => item.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(item => item.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(item => item.UploadedByKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => item.StorageKey).IsUnique();
        builder.HasIndex(item => new { item.DocumentId, item.Number }).IsUnique();
    }

    private static void ConfigureClientDocumentActivity(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<ClientDocumentActivity>();
        builder.ToTable("client_document_activities");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.ActorKind)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.PreviousStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(item => item.CurrentStatus)
            .HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.HasIndex(item => new { item.DocumentId, item.OccurredAt });
    }

    private static void ConfigureInternalNotification(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<InternalNotification>();
        builder.ToTable("internal_notifications");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Type)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.HasOne<Office>().WithMany().HasForeignKey(item => item.OfficeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TeamMember>().WithMany().HasForeignKey(item => item.RecipientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new
        {
            item.OfficeId,
            item.RecipientId,
            item.ReadAt,
            item.CreatedAt,
        });
        builder.HasIndex(item => new { item.ClientId, item.CreatedAt });
        builder.HasIndex(item => new { item.OfficeId, item.RecipientId, item.ReferenceId, item.Type, item.FiscalDueDate })
            .IsUnique().HasDatabaseName("IX_internal_notifications_fiscal_deadline")
            .HasFilter("\"FiscalDueDate\" IS NOT NULL");
    }

    private static void ConfigureSearchIndexOutbox(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<SearchIndexOutboxMessage>();
        builder.ToTable("search_index_outbox");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.EntityType)
            .HasConversion<string>().HasMaxLength(30).IsRequired();
        builder.Property(item => item.LastError).HasMaxLength(1000);
        builder.HasIndex(item => new { item.ProcessedAt, item.NextAttemptAt, item.OccurredAt });
        builder.HasIndex(item => new { item.EntityType, item.EntityId, item.OccurredAt });
    }
}

using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Clients;

public sealed class Client : Entity
{
    private static readonly (string Code, string Title, int Days)[] DefaultTasks =
    [
        ("confirm_registration", "Confirmar dados cadastrais", 2),
        ("collect_authorizations", "Coletar procurações e autorizações", 3),
        ("map_obligations", "Mapear regime e obrigações", 5),
        ("configure_document_flow", "Configurar fluxo de documentos", 5),
        ("configure_operational_system", "Configurar ERP ou sistema operacional", 7),
        ("validate_opening_data", "Validar saldos e dados de abertura", 10),
    ];

    private readonly List<ClientAssignment> _assignments = [];
    private readonly List<OnboardingTask> _onboardingTasks = [];
    private readonly List<ClientContact> _contacts = [];
    private readonly List<ClientPortalInvitation> _portalInvitations = [];
    private readonly List<DomainEvent> _domainEvents = [];

    private Client()
    {
    }

    public Guid OfficeId { get; private set; }
    public EntityType EntityType { get; private set; }
    public string TaxId { get; private set; } = string.Empty;
    public string LegalName { get; private set; } = string.Empty;
    public string TradeName { get; private set; } = string.Empty;
    public ServiceScope ServiceScope { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public DateOnly StartOfService { get; private set; }
    public ClientStatus Status { get; private set; } = ClientStatus.Onboarding;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyCollection<ClientAssignment> Assignments => _assignments.AsReadOnly();
    public IReadOnlyCollection<OnboardingTask> OnboardingTasks => _onboardingTasks.AsReadOnly();
    public IReadOnlyCollection<ClientContact> Contacts => _contacts.AsReadOnly();
    public IReadOnlyCollection<ClientPortalInvitation> PortalInvitations =>
        _portalInvitations.AsReadOnly();

    public static Client Register(
        TeamMember actor,
        TeamMember responsible,
        ClientRegistrationData data,
        DateOnly today,
        DateTimeOffset now)
    {
        if (!actor.CanRegisterClients)
        {
            throw new DomainAuthorizationException("Você não pode cadastrar clientes.");
        }

        if (!responsible.IsActive || responsible.OfficeId != actor.OfficeId)
        {
            throw new DomainValidationException(
                "O responsável deve pertencer ao mesmo escritório e estar ativo.");
        }

        var client = new Client
        {
            OfficeId = actor.OfficeId,
            EntityType = data.EntityType,
            TaxId = DocumentNumber.ForEntity(
                data.TaxId,
                data.EntityType == EntityType.Company),
            LegalName = Required(data.LegalName, "O nome ou razão social é obrigatório."),
            TradeName = data.TradeName?.Trim() ?? string.Empty,
            ServiceScope = data.ServiceScope,
            Email = data.Email?.Trim().ToLowerInvariant() ?? string.Empty,
            Phone = data.Phone?.Trim() ?? string.Empty,
            StartOfService = data.StartOfService,
            Status = ClientStatus.Onboarding,
            CreatedAt = now,
            UpdatedAt = now,
        };

        client._assignments.Add(
            new ClientAssignment(
                client.Id,
                responsible.Id,
                AccessLevel.Responsible,
                actor.Id,
                now));

        client._onboardingTasks.AddRange(
            DefaultTasks.Select(
                definition => new OnboardingTask(
                    client.Id,
                    definition.Code,
                    definition.Title,
                    today.AddDays(definition.Days),
                    responsible.Id,
                    now)));

        client._domainEvents.Add(
            new ClientRegistered(
                client.OfficeId,
                actor.Id,
                client.Id,
                client._onboardingTasks.Count,
                now));

        return client;
    }

    public void CompleteOnboardingTask(Guid taskId, TeamMember actor, DateTimeOffset now)
    {
        EnsureCanChange(actor);

        var task = _onboardingTasks.SingleOrDefault(item => item.Id == taskId)
            ?? throw new DomainNotFoundException("Tarefa de onboarding não encontrada.");

        if (!task.Complete(now))
        {
            return;
        }

        UpdatedAt = now;
        _domainEvents.Add(
            new OnboardingTaskCompleted(
                OfficeId,
                actor.Id,
                Id,
                task.Id,
                task.Code,
                now));

        if (Status == ClientStatus.Onboarding
            && _onboardingTasks.Where(item => item.IsRequired)
                .All(item => item.Status == OnboardingTaskStatus.Done))
        {
            Status = ClientStatus.Active;
            _domainEvents.Add(new ClientActivated(OfficeId, actor.Id, Id, now));
        }
    }

    public ClientContact AddContact(
        TeamMember actor,
        ClientContactData data,
        DateTimeOffset now)
    {
        EnsureCanChange(actor);

        var normalizedEmail = ClientContact.NormalizeEmail(data.Email);
        if (_contacts.Any(
                contact => contact.IsActive
                    && string.Equals(
                        contact.Email,
                        normalizedEmail,
                        StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainConflictException(
                "Já existe um contato ativo com este e-mail para o cliente.");
        }

        var contact = new ClientContact(Id, data with { Email = normalizedEmail }, now);
        _contacts.Add(contact);
        UpdatedAt = now;
        _domainEvents.Add(
            new ClientContactAdded(
                OfficeId,
                actor.Id,
                Id,
                contact.Id,
                contact.Role,
                now));
        return contact;
    }

    public ClientPortalInvitation IssuePortalInvitation(
        Guid contactId,
        TeamMember actor,
        string tokenHash,
        DateTimeOffset expiresAt,
        DateTimeOffset now)
    {
        EnsureCanChange(actor);
        var contact = _contacts.SingleOrDefault(
            item => item.Id == contactId && item.IsActive)
            ?? throw new DomainNotFoundException("Contato ativo não encontrado.");

        if (expiresAt <= now)
        {
            throw new DomainValidationException(
                "A expiração do convite deve ser posterior ao momento atual.");
        }

        if (_portalInvitations.Any(
                invitation => invitation.ContactId == contact.Id
                    && invitation.ConsumedAt is null
                    && invitation.ExpiresAt > now))
        {
            throw new DomainConflictException(
                "Já existe um convite válido para este contato.");
        }

        var invitation = new ClientPortalInvitation(
            OfficeId,
            Id,
            contact.Id,
            actor.Id,
            tokenHash,
            expiresAt,
            now);
        _portalInvitations.Add(invitation);
        _domainEvents.Add(
            new ClientPortalInvitationIssued(
                OfficeId,
                actor.Id,
                Id,
                contact.Id,
                invitation.Id,
                expiresAt,
                now));
        return invitation;
    }

    public IReadOnlyCollection<DomainEvent> PullDomainEvents()
    {
        var events = _domainEvents.ToArray();
        _domainEvents.Clear();
        return events;
    }

    public ClientAssignment? AssignMember(TeamMember actor, TeamMember member, DateTimeOffset now)
    {
        EnsureCanChange(actor);
        if (actor.Role != TeamRole.Admin || !member.IsActive || member.OfficeId != OfficeId)
        {
            throw new DomainAuthorizationException(
                "Somente administradores podem atribuir membros ativos do próprio escritório.");
        }

        if (_assignments.Any(item => item.UserId == member.Id && item.RevokedAt is null))
        {
            return null;
        }

        var assignment = new ClientAssignment(Id, member.Id,
            member.Role == TeamRole.Viewer ? AccessLevel.Viewer : AccessLevel.Contributor,
            actor.Id, now);
        _assignments.Add(assignment);
        UpdatedAt = now;
        return assignment;
    }

    public ClientAssignment? RevokeMember(TeamMember actor, TeamMember member, DateTimeOffset now)
    {
        EnsureCanChange(actor);
        if (actor.Role != TeamRole.Admin || member.OfficeId != OfficeId)
            throw new DomainAuthorizationException("Somente administradores do escritório podem remover atribuições.");
        if (member.Role == TeamRole.Admin)
            throw new DomainValidationException("Administradores acessam todos os clientes. Altere o perfil primeiro.");
        var assignment = _assignments.SingleOrDefault(item => item.UserId == member.Id && item.RevokedAt is null);
        if (assignment is null) return null;
        assignment.Revoke(now);
        UpdatedAt = now;
        return assignment;
    }

    private bool CanView(TeamMember actor) =>
        actor.IsActive && actor.OfficeId == OfficeId
        && (actor.Role == TeamRole.Admin
            || _assignments.Any(assignment => assignment.UserId == actor.Id && assignment.RevokedAt is null));

    public bool CanChange(TeamMember actor) => actor.Role != TeamRole.Viewer && CanView(actor);

    public void EnsureCanView(TeamMember actor)
    {
        if (!CanView(actor))
            throw new DomainAuthorizationException("Você não pode consultar este cliente.");
    }

    public void EnsureCanChange(TeamMember actor)
    {
        EnsureCanView(actor);

        if (actor.Role == TeamRole.Viewer)
        {
            throw new DomainAuthorizationException(
                "Usuários de consulta não podem alterar clientes.");
        }
    }

    private static string Required(string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        return value.Trim();
    }
}

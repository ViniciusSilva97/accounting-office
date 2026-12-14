using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class ServiceRequest : Entity
{
    private readonly List<ServiceRequestActivity> _activities = [];
    private readonly List<ServiceRequestDocumentLink> _documentLinks = [];

    private ServiceRequest()
    {
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid? CreatedByContactId { get; private set; }
    public Guid? CreatedByOfficeMemberId { get; private set; }
    public OfficeIntakeChannel? IntakeChannel { get; private set; }
    public ServiceRequestType Type { get; private set; }
    public ServiceRequestKind? Kind { get; private set; }
    public string? AdmissionWorkerName { get; private set; }
    public string? AdmissionJobTitle { get; private set; }
    public DateOnly? AdmissionExpectedStartDate { get; private set; }
    public AdmissionChecklistItem AdmissionReviewedItems { get; private set; }
    public ServiceRequestPriority Priority { get; private set; }
    public ServiceRequestStatus Status { get; private set; }
    public ServiceRequestApprovalStatus ApprovalStatus { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public DateOnly? DueDate { get; private set; }
    public Guid? AssignedTo { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public DateTimeOffset? ApprovalRequestedAt { get; private set; }
    public DateTimeOffset? ApprovalDecidedAt { get; private set; }
    public IReadOnlyCollection<ServiceRequestActivity> Activities => _activities.AsReadOnly();
    public IReadOnlyCollection<ServiceRequestDocumentLink> DocumentLinks =>
        _documentLinks.AsReadOnly();

    public static ServiceRequest Open(
        Guid officeId,
        Guid clientId,
        Guid contactId,
        OpenServiceRequestData data,
        DateTimeOffset now)
    {
        EnsureId(contactId, "A solicitação deve identificar o contato solicitante.");
        return Create(officeId, clientId, contactId, null, null, data, now);
    }

    public static ServiceRequest OpenOfficeAdmission(
        Guid officeId, Guid clientId, TeamMember actor, OfficeIntakeChannel channel,
        AdmissionIntakeData admission, DateTimeOffset now)
    {
        return OpenFromOffice(officeId, clientId, actor, channel, admission.ToRequestData(), now,
            "Você não pode abrir esta admissão.");
    }

    public static ServiceRequest OpenOfficeFiscal(
        Guid officeId, Guid clientId, TeamMember actor, OfficeIntakeChannel channel,
        string title, string description, DateTimeOffset now) =>
        OpenFromOffice(officeId, clientId, actor, channel,
            new OpenServiceRequestData(ServiceRequestType.Fiscal, ServiceRequestPriority.Normal, title, description), now,
            "Você não pode abrir esta solicitação fiscal.");

    private static ServiceRequest OpenFromOffice(
        Guid officeId, Guid clientId, TeamMember actor, OfficeIntakeChannel channel, OpenServiceRequestData data,
        DateTimeOffset now, string denialMessage)
    {
        if (!actor.IsActive || actor.OfficeId != officeId || actor.Role == TeamRole.Viewer)
        {
            throw new DomainAuthorizationException(denialMessage);
        }

        EnsureEnum(channel, "Informe o canal de recebimento.");
        return Create(officeId, clientId, null, actor.Id, channel, data, now);
    }

    private static ServiceRequest Create(
        Guid officeId, Guid clientId, Guid? contactId, Guid? officeMemberId, OfficeIntakeChannel? channel,
        OpenServiceRequestData data, DateTimeOffset now)
    {
        EnsureId(officeId, "A solicitação deve pertencer a um escritório.");
        EnsureId(clientId, "A solicitação deve pertencer a um cliente.");
        EnsureEnum(data.Type, "O tipo da solicitação é inválido.");
        EnsureEnum(data.Priority, "A prioridade da solicitação é inválida.");
        if (data.Kind is { } kind)
        {
            EnsureEnum(kind, "A classificação da solicitação é inválida.");
            if (kind == ServiceRequestKind.PayrollAdmission && data.Type != ServiceRequestType.Payroll)
            {
                throw new DomainValidationException("A admissão deve pertencer ao departamento pessoal.");
            }
        }

        var admission = data.Admission;
        if (admission is not null && data.Kind != ServiceRequestKind.PayrollAdmission)
        {
            throw new DomainValidationException("Os dados de contratação são exclusivos dos pedidos de admissão.");
        }

        var request = new ServiceRequest
        {
            OfficeId = officeId,
            ClientId = clientId,
            CreatedByContactId = contactId,
            CreatedByOfficeMemberId = officeMemberId,
            IntakeChannel = channel,
            Type = data.Type,
            Kind = data.Kind,
            AdmissionWorkerName = admission is null
                ? null
                : Required(admission.WorkerName, 180, "Informe o nome do trabalhador."),
            AdmissionJobTitle = admission is null
                ? null
                : Required(admission.JobTitle, 150, "Informe o cargo previsto."),
            AdmissionExpectedStartDate = admission?.ExpectedStartDate,
            Priority = data.Priority,
            Status = ServiceRequestStatus.Open,
            ApprovalStatus = ServiceRequestApprovalStatus.NotRequested,
            Title = Required(data.Title, 180, "Informe o título da solicitação."),
            Description = Required(
                data.Description,
                4000,
                "Descreva o que o escritório precisa analisar."),
            CreatedAt = now,
            UpdatedAt = now,
        };
        request._activities.Add(
            new ServiceRequestActivity(
                request.Id,
                officeMemberId.HasValue ? ServiceRequestActorKind.OfficeMember : ServiceRequestActorKind.ClientContact,
                officeMemberId ?? contactId!.Value,
                ServiceRequestActivityType.Opened,
                null,
                request.Status,
                null,
                now));
        return request;
    }

    public bool Triage(
        TeamMember actor,
        TeamMember? assignee,
        TriageServiceRequestData data,
        DateOnly today,
        DateTimeOffset now)
    {
        if (!actor.IsActive || actor.OfficeId != OfficeId || actor.Role == TeamRole.Viewer)
        {
            throw new DomainAuthorizationException(
                "Você não pode alterar esta solicitação.");
        }

        if (assignee is not null
            && (!assignee.IsActive || assignee.OfficeId != OfficeId))
        {
            throw new DomainValidationException(
                "O responsável deve estar ativo e pertencer ao mesmo escritório.");
        }

        EnsureEnum(data.Status, "O estado da solicitação é inválido.");
        EnsureEnum(data.Priority, "A prioridade da solicitação é inválida.");
        if (data.DueDate is DateOnly dueDate && dueDate < today)
        {
            throw new DomainValidationException("O prazo não pode estar no passado.");
        }

        EnsureTransition(Status, data.Status);
        if (ApprovalStatus == ServiceRequestApprovalStatus.Pending
            && data.Status != ServiceRequestStatus.WaitingClient)
        {
            throw new DomainConflictException(
                "A aprovação pendente deve ser decidida pelo cliente antes de alterar o estado.");
        }

        var previousStatus = Status;
        var assignedTo = assignee?.Id;
        var changed = Status != data.Status
            || Priority != data.Priority
            || DueDate != data.DueDate
            || AssignedTo != assignedTo;
        if (!changed)
        {
            return false;
        }

        Status = data.Status;
        Priority = data.Priority;
        DueDate = data.DueDate;
        AssignedTo = assignedTo;
        UpdatedAt = now;
        ClosedAt = Status is ServiceRequestStatus.Resolved or ServiceRequestStatus.Cancelled
            ? now
            : null;
        _activities.Add(
            new ServiceRequestActivity(
                Id,
                ServiceRequestActorKind.OfficeMember,
                actor.Id,
                ServiceRequestActivityType.Triaged,
                previousStatus,
                Status,
                null,
                now));
        return true;
    }

    public void AddComment(
        ServiceRequestActorKind actorKind,
        Guid actorId,
        string message,
        DateTimeOffset now,
        Guid? mentionedTeamMemberId = null)
    {
        EnsureEnum(actorKind, "O tipo do autor do comentário é inválido.");
        EnsureId(actorId, "O comentário deve identificar seu autor.");
        if (mentionedTeamMemberId.HasValue
            && actorKind != ServiceRequestActorKind.OfficeMember)
        {
            throw new DomainValidationException(
                "Somente o escritório pode registrar uma menção interna.");
        }

        EnsureCollaborationOpen();
        var normalizedMessage = Required(
            message,
            2000,
            "Informe o comentário.");
        UpdatedAt = now;
        _activities.Add(
            new ServiceRequestActivity(
                Id,
                actorKind,
                actorId,
                ServiceRequestActivityType.Commented,
                Status,
                Status,
                normalizedMessage,
                now,
                mentionedTeamMemberId: mentionedTeamMemberId));
    }

    public void RequestApproval(
        TeamMember actor,
        string message,
        DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureCollaborationOpen();
        if (ApprovalStatus == ServiceRequestApprovalStatus.Pending)
        {
            throw new DomainConflictException("Já existe uma aprovação pendente.");
        }

        var normalizedMessage = Required(
            message,
            2000,
            "Descreva o que o cliente deve aprovar.");
        EnsureTransition(Status, ServiceRequestStatus.WaitingClient);
        var previousStatus = Status;
        Status = ServiceRequestStatus.WaitingClient;
        ApprovalStatus = ServiceRequestApprovalStatus.Pending;
        ApprovalRequestedAt = now;
        ApprovalDecidedAt = null;
        UpdatedAt = now;
        ClosedAt = null;
        _activities.Add(
            new ServiceRequestActivity(
                Id,
                ServiceRequestActorKind.OfficeMember,
                actor.Id,
                ServiceRequestActivityType.ApprovalRequested,
                previousStatus,
                Status,
                normalizedMessage,
                now));
    }

    public void DecideApproval(
        Guid contactId,
        bool approved,
        string? message,
        DateTimeOffset now)
    {
        EnsureId(contactId, "A decisão deve identificar o contato.");
        if (ApprovalStatus != ServiceRequestApprovalStatus.Pending)
        {
            throw new DomainConflictException("Não existe uma aprovação pendente.");
        }

        ApplyApprovalDecision(ServiceRequestActorKind.ClientContact, contactId, approved,
            approved ? ServiceRequestActivityType.Approved : ServiceRequestActivityType.Rejected,
            Optional(message, 2000), now);
    }

    public void RecordOfficeApprovalDecision(
        TeamMember actor, DateTimeOffset expectedApproval, bool approved, string confirmedBy,
        DateOnly confirmedOn, OfficeIntakeChannel channel, string? evidenceReference, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureCollaborationOpen();
        if (CreatedByOfficeMemberId is null || (Kind != ServiceRequestKind.PayrollAdmission && Type != ServiceRequestType.Fiscal))
        {
            throw new DomainConflictException("O registro externo está disponível para admissões e solicitações fiscais abertas pelo escritório.");
        }

        if (ApprovalStatus != ServiceRequestApprovalStatus.Pending || ApprovalRequestedAt != expectedApproval)
        {
            throw new DomainConflictException("A aprovação mudou. Confira a solicitação e tente novamente.");
        }

        EnsureEnum(channel, "Informe o canal da decisão.");
        if (confirmedOn == default || confirmedOn > DateOnly.FromDateTime(now.UtcDateTime))
        {
            throw new DomainValidationException("Informe a data em que o cliente comunicou a decisão.");
        }

        var contactName = Required(confirmedBy, 180, "Informe o nome de quem comunicou a decisão pelo cliente.");
        var reference = Optional(evidenceReference, 500);
        var channelLabel = OfficeChannelLabel(channel);
        var decision = approved ? "Aprovada" : "Rejeitada";
        var details = FormattableString.Invariant(
            $"{decision} · Informada por {contactName} · {confirmedOn:dd/MM/yyyy} · {channelLabel}");
        if (reference is not null)
        {
            details += $" · Referência: {reference}";
        }

        ApplyApprovalDecision(ServiceRequestActorKind.OfficeMember, actor.Id, approved,
            ServiceRequestActivityType.OfficeDecision, details, now);
    }

    private void ApplyApprovalDecision(
        ServiceRequestActorKind actorKind, Guid actorId, bool approved,
        ServiceRequestActivityType activityType, string? message, DateTimeOffset now)
    {
        var previousStatus = Status;
        EnsureTransition(Status, ServiceRequestStatus.InProgress);
        Status = ServiceRequestStatus.InProgress;
        ApprovalStatus = approved
            ? ServiceRequestApprovalStatus.Approved
            : ServiceRequestApprovalStatus.Rejected;
        ApprovalDecidedAt = now;
        UpdatedAt = now;
        ClosedAt = null;
        _activities.Add(
            new ServiceRequestActivity(
                Id,
                actorKind,
                actorId,
                activityType,
                previousStatus,
                Status,
                message,
                now));
    }

    public ServiceRequestDocumentLink LinkDocument(
        ServiceRequestActorKind actorKind,
        Guid actorId,
        Guid documentId,
        ServiceRequestDocumentRole role,
        DateTimeOffset now)
    {
        EnsureEnum(actorKind, "O tipo do autor do vínculo é inválido.");
        EnsureEnum(role, "A finalidade do documento é inválida.");
        EnsureId(actorId, "O vínculo deve identificar seu autor.");
        EnsureId(documentId, "Informe o documento que será vinculado.");
        EnsureCollaborationOpen();
        if (_documentLinks.Any(link => link.DocumentId == documentId && link.IsActive))
        {
            throw new DomainConflictException("O documento já está vinculado à solicitação.");
        }

        var link = new ServiceRequestDocumentLink(
            Id,
            documentId,
            role,
            actorKind,
            actorId,
            now);
        _documentLinks.Add(link);
        UpdatedAt = now;
        _activities.Add(
            new ServiceRequestActivity(
                Id,
                actorKind,
                actorId,
                ServiceRequestActivityType.DocumentLinked,
                Status,
                Status,
                null,
                now,
                documentId));
        return link;
    }

    public ServiceRequestDocumentLink UnlinkDocument(
        ServiceRequestActorKind actorKind,
        Guid actorId,
        Guid documentId,
        DateTimeOffset now)
    {
        EnsureEnum(actorKind, "O tipo do autor do vínculo é inválido.");
        EnsureId(actorId, "A desvinculação deve identificar seu autor.");
        EnsureId(documentId, "Informe o documento que será desvinculado.");
        EnsureCollaborationOpen();
        var link = _documentLinks.SingleOrDefault(
                item => item.DocumentId == documentId && item.IsActive)
            ?? throw new DomainNotFoundException(
                "O documento não está vinculado a esta solicitação.");
        link.Unlink(actorKind, actorId, now);
        UpdatedAt = now;
        _activities.Add(
            new ServiceRequestActivity(
                Id,
                actorKind,
                actorId,
                ServiceRequestActivityType.DocumentUnlinked,
                Status,
                Status,
                null,
                now,
                documentId));
        return link;
    }

    public ServiceRequestActivity? SetAdmissionReview(
        TeamMember actor,
        AdmissionChecklistItem item,
        bool reviewed,
        DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureCollaborationOpen();
        if (Kind != ServiceRequestKind.PayrollAdmission)
        {
            throw new DomainValidationException("A conferência por item é exclusiva dos pedidos de admissão.");
        }

        var label = AdmissionChecklist.Label(item);
        if (AdmissionReviewedItems.HasFlag(item) == reviewed)
        {
            return null;
        }

        AdmissionReviewedItems = reviewed
            ? AdmissionReviewedItems | item
            : AdmissionReviewedItems & ~item;
        var activity = new ServiceRequestActivity(
            Id,
            ServiceRequestActorKind.OfficeMember,
            actor.Id,
            ServiceRequestActivityType.AdmissionReviewed,
            Status,
            Status,
            reviewed ? $"Conferido — {label}." : $"Conferência desfeita — {label}.",
            now);
        _activities.Add(activity);
        return activity;
    }

    public ServiceRequestActivity RecordPlannedEmployment(TeamMember actor, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureCollaborationOpen();
        if (Kind != ServiceRequestKind.PayrollAdmission || AdmissionExpectedStartDate is null)
        {
            throw new DomainValidationException("O vínculo exige um pedido de admissão com os dados informados.");
        }

        var activity = new ServiceRequestActivity(
            Id, ServiceRequestActorKind.OfficeMember, actor.Id, ServiceRequestActivityType.EmploymentRecorded,
            Status, Status, null, now);
        _activities.Add(activity);
        return activity;
    }

    public ServiceRequestActivity RecordExternalAdmission(
        TeamMember actor,
        PayrollEmployment employment,
        int expectedVersion,
        ExternalAdmissionStatus status,
        string? reference,
        DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureCollaborationOpen();
        if (Kind != ServiceRequestKind.PayrollAdmission || employment.RequestId != Id || employment.ClientId != ClientId)
        {
            throw new DomainValidationException("O processamento externo exige o vínculo previsto desta admissão.");
        }

        var message = employment.RecordExternalStatus(expectedVersion, status, reference);
        var activity = new ServiceRequestActivity(
            Id, ServiceRequestActorKind.OfficeMember, actor.Id, ServiceRequestActivityType.ExternalProcessing,
            Status, Status, message, now);
        _activities.Add(activity);
        return activity;
    }

    public ServiceRequestActivity? RecordAdmissionReceipt(
        TeamMember actor, PayrollEmployment employment, ClientDocumentVersion version,
        Guid? expectedVersionId, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureCollaborationOpen();
        if (Kind != ServiceRequestKind.PayrollAdmission || employment.RequestId != Id || employment.ClientId != ClientId)
        {
            throw new DomainValidationException("O comprovante exige o vínculo previsto desta admissão.");
        }

        if (!employment.SetReceipt(expectedVersionId, version.Id))
        {
            return null;
        }

        var activity = new ServiceRequestActivity(
            Id, ServiceRequestActorKind.OfficeMember, actor.Id, ServiceRequestActivityType.AdmissionReceipt,
            Status, Status, $"Versão {version.Number} indicada como comprovante do retorno.", now, version.DocumentId);
        _activities.Add(activity);
        return activity;
    }

    public ServiceRequestActivity? RecordAdmissionReceiptDelivery(
        TeamMember actor, PayrollEmployment employment, ClientDocumentVersion version,
        AdmissionReceiptDeliveryData delivery, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureCollaborationOpen();
        if (Kind != ServiceRequestKind.PayrollAdmission || employment.RequestId != Id || employment.ClientId != ClientId
            || employment.ExternalStatus != ExternalAdmissionStatus.Accepted)
        {
            throw new DomainConflictException("O registro de entrega exige um retorno de admissão aceito.");
        }

        if (employment.ReceiptVersionId != version.Id)
        {
            throw new DomainConflictException("O comprovante indicado mudou. Confira a versão antes de registrar a entrega.");
        }

        if (delivery.Channel is not (OfficeIntakeChannel.InPerson or OfficeIntakeChannel.Message or OfficeIntakeChannel.Email))
        {
            throw new DomainValidationException("Informe se o comprovante foi entregue presencialmente, por mensagem ou por e-mail.");
        }

        if (delivery.DeliveredOn == default || delivery.DeliveredOn > DateOnly.FromDateTime(now.UtcDateTime))
        {
            throw new DomainValidationException("Informe a data em que o comprovante foi entregue.");
        }

        var recipient = Required(delivery.Recipient, 180, "Informe quem recebeu o comprovante.");
        var reference = Optional(delivery.EvidenceReference, 500);
        var details = FormattableString.Invariant(
            $"Versão {version.Number} entregue a {recipient} · {delivery.DeliveredOn:dd/MM/yyyy} · {OfficeChannelLabel(delivery.Channel)}");
        if (reference is not null)
        {
            details += $" · Referência: {reference}";
        }

        var existing = _activities.SingleOrDefault(item => item.Type == ServiceRequestActivityType.ReceiptHandedOff
            && item.RelatedDocumentVersionId == version.Id);
        if (existing is not null)
        {
            if (existing.Message != details)
            {
                throw new DomainConflictException("Esta versão já tem uma entrega registrada. Consulte o histórico.");
            }

            return null;
        }

        var activity = new ServiceRequestActivity(
            Id, ServiceRequestActorKind.OfficeMember, actor.Id, ServiceRequestActivityType.ReceiptHandedOff,
            Status, Status, details, now, version.DocumentId, relatedDocumentVersionId: version.Id);
        _activities.Add(activity);
        return activity;
    }

    private static string OfficeChannelLabel(OfficeIntakeChannel channel) => channel switch
    {
        OfficeIntakeChannel.Phone => "Telefone",
        OfficeIntakeChannel.InPerson => "Presencial",
        OfficeIntakeChannel.Message => "Mensagem",
        OfficeIntakeChannel.Email => "E-mail",
        _ => throw new DomainValidationException("Informe o canal de atendimento."),
    };

    private void EnsureOfficeActor(TeamMember actor)
    {
        if (!actor.IsActive || actor.OfficeId != OfficeId || actor.Role == TeamRole.Viewer)
        {
            throw new DomainAuthorizationException(
                "Você não pode alterar esta solicitação.");
        }
    }

    private void EnsureCollaborationOpen()
    {
        if (Status is ServiceRequestStatus.Resolved or ServiceRequestStatus.Cancelled)
        {
            throw new DomainConflictException(
                "Solicitações encerradas não recebem novas interações.");
        }
    }

    private static void EnsureTransition(
        ServiceRequestStatus current,
        ServiceRequestStatus next)
    {
        if (current == next)
        {
            return;
        }

        var allowed = current switch
        {
            ServiceRequestStatus.Open => next is ServiceRequestStatus.InProgress
                or ServiceRequestStatus.WaitingClient
                or ServiceRequestStatus.Resolved
                or ServiceRequestStatus.Cancelled,
            ServiceRequestStatus.InProgress => next is ServiceRequestStatus.WaitingClient
                or ServiceRequestStatus.Resolved
                or ServiceRequestStatus.Cancelled,
            ServiceRequestStatus.WaitingClient => next is ServiceRequestStatus.InProgress
                or ServiceRequestStatus.Resolved
                or ServiceRequestStatus.Cancelled,
            ServiceRequestStatus.Resolved => next == ServiceRequestStatus.InProgress,
            ServiceRequestStatus.Cancelled => next == ServiceRequestStatus.Open,
            _ => false,
        };
        if (!allowed)
        {
            throw new DomainConflictException(
                $"Não é possível alterar a solicitação de {current} para {next}.");
        }
    }

    private static void EnsureId(Guid value, string message)
    {
        if (value == Guid.Empty)
        {
            throw new DomainValidationException(message);
        }
    }

    private static void EnsureEnum<TEnum>(TEnum value, string message)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new DomainValidationException(message);
        }
    }

    private static string Required(string value, int maximumLength, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(message);
        }

        var normalized = value.Trim();
        if (normalized.Length > maximumLength)
        {
            throw new DomainValidationException(
                $"O conteúdo deve ter no máximo {maximumLength} caracteres.");
        }

        return normalized;
    }

    private static string? Optional(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        if (normalized.Length > maximumLength)
        {
            throw new DomainValidationException(
                $"O conteúdo deve ter no máximo {maximumLength} caracteres.");
        }

        return normalized;
    }
}


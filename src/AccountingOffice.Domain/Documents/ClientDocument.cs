using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Documents;

public sealed class ClientDocument : Entity
{
    private readonly List<ClientDocumentVersion> _versions = [];
    private readonly List<ClientDocumentActivity> _activities = [];

    private ClientDocument()
    {
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public ClientDocumentCategory Category { get; private set; }
    public DateOnly? Competence { get; private set; }
    public ClientDocumentStatus Status { get; private set; }
    public Guid? DeliveredVersionId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public IReadOnlyCollection<ClientDocumentVersion> Versions => _versions.AsReadOnly();
    public IReadOnlyCollection<ClientDocumentActivity> Activities => _activities.AsReadOnly();

    public static ClientDocument Create(
        Guid officeId,
        Guid clientId,
        ClientDocumentActorKind actorKind,
        Guid actorId,
        string title,
        ClientDocumentCategory category,
        DateOnly? competence,
        StoredClientDocumentData file,
        DateTimeOffset now)
    {
        EnsureId(officeId, "O documento deve pertencer a um escritório.");
        EnsureId(clientId, "O documento deve pertencer a um cliente.");
        EnsureId(actorId, "O envio deve identificar seu autor.");
        EnsureEnum(actorKind, "O tipo do autor é inválido.");
        EnsureEnum(category, "A categoria do documento é inválida.");
        ValidateFile(file);

        var document = new ClientDocument
        {
            OfficeId = officeId,
            ClientId = clientId,
            Title = Required(title, 180, "Informe o título do documento."),
            Category = category,
            Competence = NormalizeCompetence(competence),
            Status = ClientDocumentStatus.Received,
            CreatedAt = now,
            UpdatedAt = now,
        };
        document._versions.Add(
            new ClientDocumentVersion(document.Id, 1, file, actorKind, actorId, now));
        document._activities.Add(
            new ClientDocumentActivity(
                document.Id,
                actorKind,
                actorId,
                ClientDocumentActivityType.Uploaded,
                document.Status,
                document.Status,
                now));
        return document;
    }

    public void AddOfficeVersion(
        TeamMember actor,
        StoredClientDocumentData file,
        DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        ValidateFile(file);
        _versions.Add(
            new ClientDocumentVersion(
                Id,
                _versions.Count + 1,
                file,
                ClientDocumentActorKind.OfficeMember,
                actor.Id,
                now));
        var previousStatus = Status;
        Status = ClientDocumentStatus.UnderReview;
        UpdatedAt = now;
        _activities.Add(
            new ClientDocumentActivity(
                Id,
                ClientDocumentActorKind.OfficeMember,
                actor.Id,
                ClientDocumentActivityType.VersionAdded,
                previousStatus,
                Status,
                now));
    }

    public bool Classify(
        TeamMember actor,
        string title,
        ClientDocumentCategory category,
        DateOnly? competence,
        DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureEnum(category, "A categoria do documento é inválida.");
        var normalizedTitle = Required(title, 180, "Informe o título do documento.");
        var normalizedCompetence = NormalizeCompetence(competence);
        var metadataChanged = Title != normalizedTitle
            || Category != category
            || Competence != normalizedCompetence;
        var nextStatus = Status switch
        {
            ClientDocumentStatus.Received => ClientDocumentStatus.UnderReview,
            ClientDocumentStatus.ReadyForDelivery when metadataChanged =>
                ClientDocumentStatus.UnderReview,
            _ => Status,
        };
        if (!metadataChanged && Status == nextStatus)
        {
            return false;
        }

        var previousStatus = Status;
        Title = normalizedTitle;
        Category = category;
        Competence = normalizedCompetence;
        Status = nextStatus;
        UpdatedAt = now;
        _activities.Add(
            new ClientDocumentActivity(
                Id,
                ClientDocumentActorKind.OfficeMember,
                actor.Id,
                ClientDocumentActivityType.Classified,
                previousStatus,
                Status,
                now));
        return true;
    }

    public void DeliverLatest(TeamMember actor, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        var latest = _versions.OrderByDescending(version => version.Number).First();
        if (DeliveredVersionId == latest.Id && Status == ClientDocumentStatus.Delivered)
        {
            throw new DomainConflictException("A versão mais recente já foi entregue ao cliente.");
        }

        if (Status != ClientDocumentStatus.ReadyForDelivery)
        {
            throw new DomainConflictException(
                "Conclua a análise antes de entregar o documento ao cliente.");
        }

        var previousStatus = Status;
        DeliveredVersionId = latest.Id;
        Status = ClientDocumentStatus.Delivered;
        DeliveredAt = now;
        UpdatedAt = now;
        _activities.Add(
            new ClientDocumentActivity(
                Id,
                ClientDocumentActorKind.OfficeMember,
                actor.Id,
                ClientDocumentActivityType.Delivered,
                previousStatus,
                Status,
                now));
    }

    public void CompleteReview(TeamMember actor, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        if (Status == ClientDocumentStatus.Received)
        {
            throw new DomainConflictException(
                "Classifique o documento antes de concluir a análise.");
        }

        if (Status == ClientDocumentStatus.ReadyForDelivery)
        {
            throw new DomainConflictException("A análise deste documento já foi concluída.");
        }

        if (Status == ClientDocumentStatus.Delivered)
        {
            throw new DomainConflictException("O documento já foi entregue ao cliente.");
        }

        var previousStatus = Status;
        Status = ClientDocumentStatus.ReadyForDelivery;
        UpdatedAt = now;
        _activities.Add(
            new ClientDocumentActivity(
                Id,
                ClientDocumentActorKind.OfficeMember,
                actor.Id,
                ClientDocumentActivityType.ReviewCompleted,
                previousStatus,
                Status,
                now));
    }

    public bool CanClientDownload(ClientDocumentVersion version) =>
        version.DocumentId == Id
        && (version.UploadedByKind == ClientDocumentActorKind.ClientContact
            || version.Id == DeliveredVersionId);

    private void EnsureOfficeActor(TeamMember actor)
    {
        if (!actor.IsActive || actor.OfficeId != OfficeId || actor.Role == TeamRole.Viewer)
        {
            throw new DomainAuthorizationException("Você não pode alterar este documento.");
        }
    }

    private static DateOnly? NormalizeCompetence(DateOnly? competence) =>
        competence is DateOnly value ? new DateOnly(value.Year, value.Month, 1) : null;

    private static void ValidateFile(StoredClientDocumentData file)
    {
        if (string.IsNullOrWhiteSpace(file.StorageKey)
            || string.IsNullOrWhiteSpace(file.OriginalFileName)
            || string.IsNullOrWhiteSpace(file.ContentType)
            || string.IsNullOrWhiteSpace(file.Sha256)
            || file.SizeBytes <= 0)
        {
            throw new DomainValidationException("O arquivo do documento é inválido.");
        }

        if (file.OriginalFileName.Length > 255 || file.StorageKey.Length > 500)
        {
            throw new DomainValidationException("O nome do arquivo é muito longo.");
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
}


using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Domain.Support;

public sealed class SupportConversation : Entity
{
    private readonly List<SupportConversationEntry> _entries = [];

    private SupportConversation()
    {
    }

    public Guid OfficeId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid CreatedByContactId { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public SupportConversationStatus Status { get; private set; }
    public Guid? RelatedServiceRequestId { get; private set; }
    public Guid? RelatedDocumentId { get; private set; }
    public Guid? AssignedToMemberId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public IReadOnlyCollection<SupportConversationEntry> Entries => _entries.AsReadOnly();

    public static SupportConversation Open(
        Guid officeId,
        Guid clientId,
        Guid contactId,
        string subject,
        string message,
        Guid? relatedServiceRequestId,
        Guid? relatedDocumentId,
        DateTimeOffset now)
    {
        EnsureId(officeId, "O atendimento deve pertencer a um escritório.");
        EnsureId(clientId, "O atendimento deve pertencer a um cliente.");
        EnsureId(contactId, "O atendimento deve identificar o contato solicitante.");
        EnsureOptionalId(relatedServiceRequestId, "A solicitação relacionada é inválida.");
        EnsureOptionalId(relatedDocumentId, "O documento relacionado é inválido.");

        var conversation = new SupportConversation
        {
            OfficeId = officeId,
            ClientId = clientId,
            CreatedByContactId = contactId,
            Subject = Required(subject, 180, "Informe o assunto do atendimento."),
            Status = SupportConversationStatus.WaitingOffice,
            RelatedServiceRequestId = relatedServiceRequestId,
            RelatedDocumentId = relatedDocumentId,
            CreatedAt = now,
            UpdatedAt = now,
        };
        conversation._entries.Add(
            new SupportConversationEntry(
                conversation.Id,
                SupportActorKind.ClientContact,
                contactId,
                SupportConversationEntryType.Opened,
                null,
                conversation.Status,
                Required(message, 4000, "Descreva como o escritório pode ajudar."),
                now));
        return conversation;
    }

    public void AddClientMessage(Guid contactId, string message, DateTimeOffset now)
    {
        EnsureId(contactId, "A mensagem deve identificar o contato.");
        EnsureOpen();
        var previousStatus = Status;
        Status = SupportConversationStatus.WaitingOffice;
        UpdatedAt = now;
        _entries.Add(
            new SupportConversationEntry(
                Id,
                SupportActorKind.ClientContact,
                contactId,
                SupportConversationEntryType.MessageAdded,
                previousStatus,
                Status,
                Required(message, 4000, "Informe a mensagem."),
                now));
    }

    public void AddOfficeMessage(TeamMember actor, string message, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        EnsureOpen();
        var previousStatus = Status;
        Status = SupportConversationStatus.WaitingClient;
        AssignedToMemberId ??= actor.Id;
        UpdatedAt = now;
        _entries.Add(
            new SupportConversationEntry(
                Id,
                SupportActorKind.OfficeMember,
                actor.Id,
                SupportConversationEntryType.MessageAdded,
                previousStatus,
                Status,
                Required(message, 4000, "Informe a mensagem."),
                now));
    }

    public void Close(TeamMember actor, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        if (Status == SupportConversationStatus.Closed)
        {
            return;
        }

        var previousStatus = Status;
        Status = SupportConversationStatus.Closed;
        AssignedToMemberId ??= actor.Id;
        UpdatedAt = now;
        ClosedAt = now;
        _entries.Add(
            new SupportConversationEntry(
                Id,
                SupportActorKind.OfficeMember,
                actor.Id,
                SupportConversationEntryType.Closed,
                previousStatus,
                Status,
                null,
                now));
    }

    public void Reopen(TeamMember actor, DateTimeOffset now)
    {
        EnsureOfficeActor(actor);
        if (Status != SupportConversationStatus.Closed)
        {
            return;
        }

        var previousStatus = Status;
        Status = SupportConversationStatus.WaitingOffice;
        AssignedToMemberId ??= actor.Id;
        UpdatedAt = now;
        ClosedAt = null;
        _entries.Add(
            new SupportConversationEntry(
                Id,
                SupportActorKind.OfficeMember,
                actor.Id,
                SupportConversationEntryType.Reopened,
                previousStatus,
                Status,
                null,
                now));
    }

    private void EnsureOfficeActor(TeamMember actor)
    {
        if (!actor.IsActive || actor.OfficeId != OfficeId || actor.Role == TeamRole.Viewer)
        {
            throw new DomainAuthorizationException("Você não pode alterar este atendimento.");
        }
    }

    private void EnsureOpen()
    {
        if (Status == SupportConversationStatus.Closed)
        {
            throw new DomainConflictException(
                "O atendimento está encerrado. Solicite ao escritório a reabertura.");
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

    private static void EnsureId(Guid value, string message)
    {
        if (value == Guid.Empty)
        {
            throw new DomainValidationException(message);
        }
    }

    private static void EnsureOptionalId(Guid? value, string message)
    {
        if (value == Guid.Empty)
        {
            throw new DomainValidationException(message);
        }
    }
}

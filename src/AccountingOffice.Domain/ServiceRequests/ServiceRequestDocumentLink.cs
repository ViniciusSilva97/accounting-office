using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class ServiceRequestDocumentLink : Entity
{
    private ServiceRequestDocumentLink()
    {
    }

    internal ServiceRequestDocumentLink(
        Guid requestId,
        Guid documentId,
        ServiceRequestDocumentRole role,
        ServiceRequestActorKind actorKind,
        Guid actorId,
        DateTimeOffset linkedAt)
    {
        RequestId = requestId;
        DocumentId = documentId;
        Role = role;
        LinkedByKind = actorKind;
        LinkedByActorId = actorId;
        LinkedAt = linkedAt;
    }

    public Guid RequestId { get; private set; }
    public Guid DocumentId { get; private set; }
    public ServiceRequestDocumentRole Role { get; private set; }
    public ServiceRequestActorKind LinkedByKind { get; private set; }
    public Guid LinkedByActorId { get; private set; }
    public DateTimeOffset LinkedAt { get; private set; }
    public ServiceRequestActorKind? UnlinkedByKind { get; private set; }
    public Guid? UnlinkedByActorId { get; private set; }
    public DateTimeOffset? UnlinkedAt { get; private set; }
    public bool IsActive => UnlinkedAt is null;

    internal void Unlink(
        ServiceRequestActorKind actorKind,
        Guid actorId,
        DateTimeOffset unlinkedAt)
    {
        if (!IsActive)
        {
            throw new DomainConflictException("O documento já foi desvinculado da solicitação.");
        }

        UnlinkedByKind = actorKind;
        UnlinkedByActorId = actorId;
        UnlinkedAt = unlinkedAt;
    }
}


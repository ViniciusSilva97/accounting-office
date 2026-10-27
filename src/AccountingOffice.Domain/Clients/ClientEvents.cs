using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Clients;

public sealed record ClientRegistered(
    Guid OfficeId,
    Guid ActorId,
    Guid ClientId,
    int OnboardingTasksCreated,
    DateTimeOffset At) : DomainEvent(At);

public sealed record OnboardingTaskCompleted(
    Guid OfficeId,
    Guid ActorId,
    Guid ClientId,
    Guid TaskId,
    string Code,
    DateTimeOffset At) : DomainEvent(At);

public sealed record ClientActivated(
    Guid OfficeId,
    Guid ActorId,
    Guid ClientId,
    DateTimeOffset At) : DomainEvent(At);

public sealed record ClientContactAdded(
    Guid OfficeId,
    Guid ActorId,
    Guid ClientId,
    Guid ContactId,
    ClientContactRole Role,
    DateTimeOffset At) : DomainEvent(At);

public sealed record ClientPortalInvitationIssued(
    Guid OfficeId,
    Guid ActorId,
    Guid ClientId,
    Guid ContactId,
    Guid InvitationId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset At) : DomainEvent(At);


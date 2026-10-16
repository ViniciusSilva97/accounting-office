using AccountingOffice.Domain.Clients;

namespace AccountingOffice.Application.Clients;

public sealed record BootstrapOfficeCommand(
    string LegalName,
    string? TradeName,
    string TaxId,
    string OfficeEmail,
    string AdminEmail,
    string AdminName,
    string AdminPassword);

public sealed record BootstrapOfficeResult(Guid OfficeId, Guid AdminId);

public sealed record RegisterClientCommand(
    Guid ActorId,
    Guid? ResponsibleId,
    EntityType EntityType,
    string TaxId,
    string LegalName,
    string? TradeName,
    ServiceScope ServiceScope,
    string? Email,
    string? Phone,
    DateOnly StartOfService);

public sealed record AddClientContactCommand(
    Guid ActorId,
    Guid ClientId,
    string FullName,
    string Email,
    string? Phone,
    ClientContactRole Role);

public sealed record ClientSnapshot(
    Guid Id,
    Guid OfficeId,
    EntityType EntityType,
    string TaxId,
    string LegalName,
    string TradeName,
    ServiceScope ServiceScope,
    ClientStatus Status,
    DateOnly StartOfService,
    IReadOnlyCollection<AssignmentSnapshot> Assignments,
    IReadOnlyCollection<OnboardingTaskSnapshot> OnboardingTasks,
    IReadOnlyCollection<ClientContactSnapshot> Contacts);

public sealed record AssignmentSnapshot(Guid UserId, AccessLevel AccessLevel);

public sealed record OnboardingTaskSnapshot(
    Guid Id,
    string Code,
    string Title,
    OnboardingTaskStatus Status,
    DateOnly DueDate,
    Guid AssignedTo,
    DateTimeOffset? CompletedAt);

public sealed record ClientContactSnapshot(
    Guid Id,
    string FullName,
    string Email,
    string Phone,
    ClientContactRole Role,
    bool IsActive);

public sealed record CompleteOnboardingTaskCommand(Guid ActorId, Guid ClientId, Guid TaskId);

public sealed record AuditSnapshot(
    Guid Id,
    Guid ActorId,
    Guid? ClientId,
    string Action,
    string ObjectType,
    Guid ObjectId,
    string MetadataJson,
    DateTimeOffset OccurredAt);

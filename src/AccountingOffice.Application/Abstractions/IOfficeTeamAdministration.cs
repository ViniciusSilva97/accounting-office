using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.Abstractions;

public sealed record TeamMemberSummary(Guid Id, string FullName, string Email, TeamRole Role,
    bool IsActive, bool PendingActivation);
public sealed record TeamClientSummary(Guid Id, string Name, IReadOnlyList<Guid> MemberIds);
public sealed record OfficeTeamSummary(IReadOnlyList<TeamMemberSummary> Members,
    IReadOnlyList<TeamClientSummary> Clients);
public sealed record TeamActivation(Guid MemberId, string Email, string Token);

public interface IOfficeTeamAdministration
{
    Task<OfficeTeamSummary> ListAsync(Guid actorId, CancellationToken cancellationToken);
    Task<TeamActivation> CreateAsync(Guid actorId, string name, string email, TeamRole role,
        CancellationToken cancellationToken);
    Task<TeamActivation> ReissueAsync(Guid actorId, Guid memberId, CancellationToken cancellationToken);
    Task UpdateAccessAsync(Guid actorId, Guid memberId, TeamRole role, bool isActive,
        CancellationToken cancellationToken);
    Task RevokeAsync(Guid actorId, Guid memberId, Guid clientId, CancellationToken cancellationToken);
    Task AssignAsync(Guid actorId, Guid memberId, Guid clientId, CancellationToken cancellationToken);
}

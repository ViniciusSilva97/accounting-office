using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;

namespace AccountingOffice.Application.Search;

public sealed class SearchGlobalHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    ISystemSearchIndex searchIndex)
{
    private const int MaximumTermLength = 120;
    private const int MaximumPageSize = 50;

    public async Task<GlobalSearchPage> HandleAsync(
        Guid actorId,
        GlobalSearchQuery query,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        if (!actor.IsActive)
        {
            throw new DomainAuthorizationException("O usuário está inativo.");
        }

        var term = query.Term?.Trim() ?? string.Empty;
        if (term.Length > MaximumTermLength)
        {
            throw new DomainValidationException(
                $"A pesquisa deve ter no máximo {MaximumTermLength} caracteres.");
        }

        if (query.Page < 1)
        {
            throw new DomainValidationException("A página deve ser maior que zero.");
        }

        if (query.PageSize is < 1 or > MaximumPageSize)
        {
            throw new DomainValidationException(
                $"A quantidade por página deve estar entre 1 e {MaximumPageSize}.");
        }

        if (query.EntityType is not null && !Enum.IsDefined(query.EntityType.Value))
        {
            throw new DomainValidationException("O tipo de resultado informado é inválido.");
        }

        if (term.Length < 2)
        {
            return new GlobalSearchPage([], 0, query.Page, query.PageSize, true, null);
        }

        var accessibleClients = await clients.ListAccessibleAsync(
            actor.OfficeId,
            actor.Id,
            actor.Role == TeamRole.Admin,
            cancellationToken);
        var clientIds = accessibleClients.Select(client => client.Id).ToArray();
        if (clientIds.Length == 0)
        {
            return new GlobalSearchPage([], 0, query.Page, query.PageSize, true, null);
        }

        var response = await searchIndex.SearchAsync(
            term,
            query.EntityType,
            new SearchScope(actor.OfficeId, clientIds),
            (query.Page - 1) * query.PageSize,
            query.PageSize,
            cancellationToken);

        return new GlobalSearchPage(
            response.Hits,
            response.TotalCount,
            query.Page,
            query.PageSize,
            response.IsAvailable,
            response.UnavailableReason);
    }
}

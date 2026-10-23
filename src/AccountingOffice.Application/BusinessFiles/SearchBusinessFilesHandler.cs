using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class SearchBusinessFilesHandler(
    IClientRepository clients,
    ITeamMemberRepository members,
    IOfficeRepository offices,
    IBusinessFileRepository files)
{
    private const int MaximumTermLength = 100;
    private const int MaximumFormatLength = 80;
    private const int MaximumPageSize = 100;

    public async Task<BusinessFileSearchPage> HandleAsync(
        Guid actorId,
        Guid clientId,
        SearchBusinessFilesQuery query,
        CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanView(actor);

        var office = await offices.GetAsync(client.OfficeId, cancellationToken)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        var timezone = OfficeTimeZoneResolver.Resolve(office.Timezone);
        var criteria = Normalize(query, timezone);
        var result = await files.SearchByClientAsync(client.Id, criteria, cancellationToken);

        return new BusinessFileSearchPage(
            result.Items.Select(BusinessFileSnapshotFactory.Create).ToArray(),
            result.TotalCount,
            criteria.Page,
            criteria.PageSize);
    }

    private static BusinessFileSearchCriteria Normalize(
        SearchBusinessFilesQuery query,
        TimeZoneInfo timezone)
    {
        var term = Optional(query.Term, MaximumTermLength, "A pesquisa");
        var format = Optional(query.DetectedFormat, MaximumFormatLength, "O formato");
        if (query.Status is not null && !Enum.IsDefined(query.Status.Value))
        {
            throw new DomainValidationException("O estado informado é inválido.");
        }

        if (query.SentFrom is not null
            && query.SentTo is not null
            && query.SentFrom > query.SentTo)
        {
            throw new DomainValidationException(
                "A data inicial não pode ser posterior à data final.");
        }

        if (query.SentTo == DateOnly.MaxValue)
        {
            throw new DomainValidationException("A data final informada é inválida.");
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

        return new BusinessFileSearchCriteria(
            term,
            query.Status,
            format,
            query.SentFrom is null ? null : StartOfDay(query.SentFrom.Value, timezone),
            query.SentTo is null ? null : StartOfDay(query.SentTo.Value.AddDays(1), timezone),
            query.Page,
            query.PageSize);
    }

    private static DateTimeOffset StartOfDay(DateOnly date, TimeZoneInfo timezone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        if (timezone.IsInvalidTime(local))
        {
            throw new DomainValidationException(
                "O intervalo informado contém um horário inválido no fuso do escritório.");
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, timezone), TimeSpan.Zero);
    }

    private static string? Optional(string? value, int maximumLength, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        if (normalized.Length > maximumLength)
        {
            throw new DomainValidationException(
                $"{label} deve ter no máximo {maximumLength} caracteres.");
        }

        return normalized;
    }
}

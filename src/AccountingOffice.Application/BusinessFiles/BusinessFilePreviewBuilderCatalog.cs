using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class BusinessFilePreviewBuilderCatalog(
    IEnumerable<IBusinessFilePreviewBuilder> builders)
{
    private readonly IReadOnlyList<IBusinessFilePreviewBuilder> _builders = builders
        .OrderByDescending(builder => builder.Priority)
        .ThenBy(builder => builder.Name, StringComparer.Ordinal)
        .ToArray();

    public IBusinessFilePreviewBuilder? Resolve(BusinessFileProbe probe)
    {
        var matches = _builders.Where(builder => builder.CanBuild(probe)).ToArray();
        if (matches.Length == 0)
        {
            return null;
        }

        if (matches.Length > 1 && matches[0].Priority == matches[1].Priority)
        {
            throw new DomainConflictException(
                "Mais de um visualizador com a mesma prioridade reconheceu o arquivo.");
        }

        return matches[0];
    }
}


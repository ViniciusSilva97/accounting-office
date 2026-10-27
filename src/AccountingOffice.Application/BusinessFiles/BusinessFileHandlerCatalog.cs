using AccountingOffice.Domain.Common;

namespace AccountingOffice.Application.BusinessFiles;

public sealed class BusinessFileHandlerCatalog(IEnumerable<IBusinessFileHandler> handlers)
{
    private readonly IReadOnlyList<IBusinessFileHandler> _handlers = handlers
        .OrderByDescending(handler => handler.Priority)
        .ThenBy(handler => handler.Name, StringComparer.Ordinal)
        .ToArray();

    public IBusinessFileHandler? Resolve(BusinessFileProbe probe)
    {
        var matches = _handlers.Where(handler => handler.CanHandle(probe)).ToArray();
        if (matches.Length == 0)
        {
            return null;
        }

        if (matches.Length > 1 && matches[0].Priority == matches[1].Priority)
        {
            throw new DomainConflictException(
                "Mais de um adaptador com a mesma prioridade reconheceu o arquivo.");
        }

        return matches[0];
    }
}


using AccountingOffice.Application.Search;
using AccountingOffice.Domain.BusinessFiles;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.ServiceRequests;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Search;

public sealed class SearchProjectionSource(AccountingOfficeDbContext dbContext)
    : ISearchProjectionSource
{
    public Task<IReadOnlyList<SearchIndexDocument>> ReadAllAsync(
        CancellationToken cancellationToken) =>
        ReadCoreAsync(null, cancellationToken);

    public Task<IReadOnlyList<SearchIndexDocument>> ReadAsync(
        IReadOnlyCollection<SearchEntityReference> references,
        CancellationToken cancellationToken) =>
        ReadCoreAsync(references, cancellationToken);

    private async Task<IReadOnlyList<SearchIndexDocument>> ReadCoreAsync(
        IReadOnlyCollection<SearchEntityReference>? references,
        CancellationToken cancellationToken)
    {
        var requested = references?
            .GroupBy(reference => reference.EntityType)
            .ToDictionary(
                group => group.Key,
                group => group.Select(reference => reference.EntityId).Distinct().ToArray());

        var clientsQuery = dbContext.Clients.AsNoTracking().AsQueryable();
        var requestsQuery = dbContext.ServiceRequests.AsNoTracking().AsQueryable();
        var documentsQuery = dbContext.ClientDocuments.AsNoTracking()
            .Include(document => document.Versions)
            .AsQueryable();
        var filesQuery = dbContext.BusinessFiles.AsNoTracking().AsQueryable();

        if (requested is not null)
        {
            clientsQuery = Filter(
                clientsQuery,
                requested,
                SearchEntityType.Client,
                client => client.Id);
            requestsQuery = Filter(
                requestsQuery,
                requested,
                SearchEntityType.ServiceRequest,
                request => request.Id);
            documentsQuery = Filter(
                documentsQuery,
                requested,
                SearchEntityType.ClientDocument,
                document => document.Id);
            filesQuery = Filter(
                filesQuery,
                requested,
                SearchEntityType.BusinessFile,
                file => file.Id);
        }

        var clients = await clientsQuery.ToListAsync(cancellationToken);
        var requests = await requestsQuery.ToListAsync(cancellationToken);
        var documents = await documentsQuery.ToListAsync(cancellationToken);
        var files = await filesQuery.ToListAsync(cancellationToken);

        var requiredClientIds = clients.Select(client => client.Id)
            .Concat(requests.Select(request => request.ClientId))
            .Concat(documents.Select(document => document.ClientId))
            .Concat(files.Select(file => file.ClientId))
            .Distinct()
            .ToArray();
        var clientNames = await dbContext.Clients.AsNoTracking()
            .Where(client => requiredClientIds.Contains(client.Id))
            .ToDictionaryAsync(
                client => client.Id,
                client => DisplayName(client),
                cancellationToken);

        var result = new List<SearchIndexDocument>(
            clients.Count + requests.Count + documents.Count + files.Count);
        result.AddRange(clients.Select(ToSearchDocument));
        result.AddRange(requests.Select(request => ToSearchDocument(
            request,
            clientNames.GetValueOrDefault(request.ClientId, "Cliente"))));
        result.AddRange(documents.Select(document => ToSearchDocument(
            document,
            clientNames.GetValueOrDefault(document.ClientId, "Cliente"))));
        result.AddRange(files.Select(file => ToSearchDocument(
            file,
            clientNames.GetValueOrDefault(file.ClientId, "Cliente"))));
        return result;
    }

    private static IQueryable<T> Filter<T>(
        IQueryable<T> query,
        IReadOnlyDictionary<SearchEntityType, Guid[]> requested,
        SearchEntityType entityType,
        System.Linq.Expressions.Expression<Func<T, Guid>> idSelector)
    {
        if (!requested.TryGetValue(entityType, out var ids) || ids.Length == 0)
        {
            return query.Where(_ => false);
        }

        return query.Where(BuildContains(idSelector, ids));
    }

    private static System.Linq.Expressions.Expression<Func<T, bool>> BuildContains<T>(
        System.Linq.Expressions.Expression<Func<T, Guid>> idSelector,
        Guid[] ids)
    {
        var body = System.Linq.Expressions.Expression.Call(
            typeof(Enumerable),
            nameof(Enumerable.Contains),
            [typeof(Guid)],
            System.Linq.Expressions.Expression.Constant(ids),
            idSelector.Body);
        return System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(
            body,
            idSelector.Parameters);
    }

    private static SearchIndexDocument ToSearchDocument(Client client)
    {
        var title = DisplayName(client);
        return Create(
            SearchEntityType.Client,
            client.Id,
            client.OfficeId,
            client.Id,
            title,
            $"Cliente · {client.EntityType} · {client.ServiceScope}",
            Join(client.LegalName, client.TradeName, client.TaxId, client.Email, client.Phone),
            ClientStatusLabel(client.Status),
            client.UpdatedAt,
            $"/clients/{client.Id}");
    }

    private static SearchIndexDocument ToSearchDocument(
        ServiceRequest request,
        string clientName) =>
        Create(
            SearchEntityType.ServiceRequest,
            request.Id,
            request.OfficeId,
            request.ClientId,
            request.Title,
            $"Solicitação · {clientName} · {RequestTypeLabel(request.Type)}",
            Join(request.Title, clientName, RequestTypeLabel(request.Type), request.Priority.ToString()),
            RequestStatusLabel(request.Status),
            request.UpdatedAt,
            $"/clients/{request.ClientId}/requests");

    private static SearchIndexDocument ToSearchDocument(
        ClientDocument document,
        string clientName)
    {
        var fileNames = document.Versions.Select(version => version.OriginalFileName);
        return Create(
            SearchEntityType.ClientDocument,
            document.Id,
            document.OfficeId,
            document.ClientId,
            document.Title,
            $"Documento · {clientName} · {DocumentCategoryLabel(document.Category)}",
            Join(
                new string?[]
                {
                    document.Title,
                    clientName,
                    DocumentCategoryLabel(document.Category),
                    document.Competence?.ToString("MM/yyyy"),
                }.Concat(fileNames)),
            DocumentStatusLabel(document.Status),
            document.UpdatedAt,
            $"/clients/{document.ClientId}/documents");
    }

    private static SearchIndexDocument ToSearchDocument(
        BusinessFile file,
        string clientName) =>
        Create(
            SearchEntityType.BusinessFile,
            file.Id,
            file.OfficeId,
            file.ClientId,
            file.OriginalFileName,
            $"{BusinessFileSearchVocabulary.Category(file.DetectedFormat)} · {clientName} · "
                + $"{file.DetectedFormat ?? "Formato pendente"}",
            Join(
                file.OriginalFileName,
                clientName,
                file.DetectedFormat,
                file.DetectedLayoutVersion,
                BusinessFileSearchVocabulary.Keywords(
                    file.DetectedFormat,
                    file.DetectedLayoutVersion)),
            BusinessFileStatusLabel(file.Status),
            file.UpdatedAt,
            $"/clients/{file.ClientId}/business-files");

    private static SearchIndexDocument Create(
        SearchEntityType entityType,
        Guid entityId,
        Guid officeId,
        Guid clientId,
        string title,
        string subtitle,
        string keywords,
        string status,
        DateTimeOffset updatedAt,
        string url) =>
        new(
            $"{entityType}_{entityId:N}",
            officeId.ToString("D"),
            clientId.ToString("D"),
            entityType.ToString(),
            entityId.ToString("D"),
            title,
            subtitle,
            keywords,
            status,
            updatedAt.ToUnixTimeMilliseconds(),
            url);

    private static string DisplayName(Client client) =>
        string.IsNullOrWhiteSpace(client.TradeName) ? client.LegalName : client.TradeName;

    private static string Join(params string?[] values) => Join((IEnumerable<string?>)values);

    private static string Join(IEnumerable<string?> values) =>
        string.Join(' ', values.Where(value => !string.IsNullOrWhiteSpace(value)));

    private static string ClientStatusLabel(ClientStatus status) => status switch
    {
        ClientStatus.Onboarding => "Em implantação",
        ClientStatus.Active => "Ativo",
        ClientStatus.Suspended => "Suspenso",
        ClientStatus.Closed => "Encerrado",
        _ => status.ToString(),
    };

    private static string RequestTypeLabel(ServiceRequestType type) => type switch
    {
        ServiceRequestType.Payroll => "Folha de pagamento",
        ServiceRequestType.General => "Geral",
        ServiceRequestType.Document => "Documento",
        ServiceRequestType.Fiscal => "Fiscal e tributário",
        ServiceRequestType.Accounting => "Contábil",
        _ => type.ToString(),
    };

    private static string RequestStatusLabel(ServiceRequestStatus status) => status switch
    {
        ServiceRequestStatus.Open => "Aberta",
        ServiceRequestStatus.InProgress => "Em andamento",
        ServiceRequestStatus.WaitingClient => "Aguardando cliente",
        ServiceRequestStatus.Resolved => "Resolvida",
        ServiceRequestStatus.Cancelled => "Cancelada",
        _ => status.ToString(),
    };

    private static string DocumentCategoryLabel(ClientDocumentCategory category) => category switch
    {
        ClientDocumentCategory.Other => "Outro",
        ClientDocumentCategory.Corporate => "Societário",
        ClientDocumentCategory.Accounting => "Contábil",
        ClientDocumentCategory.Fiscal => "Fiscal",
        ClientDocumentCategory.Payroll => "Folha de pagamento",
        ClientDocumentCategory.Financial => "Financeiro",
        _ => category.ToString(),
    };

    private static string DocumentStatusLabel(ClientDocumentStatus status) => status switch
    {
        ClientDocumentStatus.Received => "Recebido",
        ClientDocumentStatus.UnderReview => "Em análise",
        ClientDocumentStatus.ReadyForDelivery => "Pronto para entrega",
        ClientDocumentStatus.Delivered => "Entregue",
        _ => status.ToString(),
    };

    private static string BusinessFileStatusLabel(BusinessFileStatus status) => status switch
    {
        BusinessFileStatus.Received => "Recebido",
        BusinessFileStatus.Queued => "Na fila",
        BusinessFileStatus.Processing => "Em processamento",
        BusinessFileStatus.Completed => "Analisado",
        BusinessFileStatus.Unsupported => "Formato ainda não suportado",
        BusinessFileStatus.Failed => "Falha controlada",
        _ => status.ToString(),
    };
}

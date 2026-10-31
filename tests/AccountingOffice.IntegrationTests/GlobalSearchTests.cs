using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Search;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Infrastructure.Search;
using Meilisearch;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AccountingOffice.IntegrationTests;

public sealed class GlobalSearchTests
{
    [Theory]
    [InlineData("NF-e", "Arquivo fiscal", "nota fiscal eletrônica")]
    [InlineData("NFC-e", "Arquivo fiscal", "cupom fiscal")]
    [InlineData("CT-e", "Arquivo fiscal", "transporte")]
    [InlineData("MDF-e", "Arquivo fiscal", "manifesto eletrônico")]
    [InlineData("NFS-e nacional", "Arquivo fiscal", "serviços")]
    [InlineData("Confirmação da operação", "Arquivo fiscal", "manifestação")]
    [InlineData("AFD", "Arquivo trabalhista", "controle de ponto")]
    [InlineData("AEJ", "Arquivo trabalhista", "jornada")]
    [InlineData("OFX", "Arquivo financeiro", "extrato bancário")]
    [InlineData("CNAB 240", "Arquivo financeiro", "remessa retorno")]
    [InlineData("XML:root", "Arquivo estruturado", "arquivo XML")]
    public void Business_file_vocabulary_exposes_only_safe_operational_aliases(
        string format,
        string category,
        string expectedAlias)
    {
        Assert.Equal(category, BusinessFileSearchVocabulary.Category(format));
        var keywords = BusinessFileSearchVocabulary.Keywords(format, "1.00");
        Assert.Contains(expectedAlias, keywords);
        Assert.Contains("leiaute 1.00", keywords);
    }

    [Fact]
    public async Task Meilisearch_contract_indexes_filters_and_returns_document()
    {
        var url = Environment.GetEnvironmentVariable("TEST_MEILI_URL");
        var masterKey = Environment.GetEnvironmentVariable("TEST_MEILI_MASTER_KEY");
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(masterKey))
        {
            return;
        }

        var client = new MeilisearchClient(url, masterKey);
        for (var attempt = 0; attempt < 20 && !await client.IsHealthyAsync(); attempt++)
        {
            await Task.Delay(250);
        }

        Assert.True(await client.IsHealthyAsync());
        var indexUid = $"accounting-office-test-{Guid.NewGuid():N}";
        var search = new MeilisearchSystemSearchIndex(
            client,
            Options.Create(
                new MeilisearchOptions
                {
                    Enabled = true,
                    Url = url,
                    MasterKey = masterKey,
                    IndexUid = indexUid,
                }),
            NullLogger<MeilisearchSystemSearchIndex>.Instance);
        var officeId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var entityId = Guid.NewGuid();
        var inaccessibleClientId = Guid.NewGuid();
        var otherOfficeId = Guid.NewGuid();
        var document = new SearchIndexDocument(
            $"Client_{entityId:N}",
            officeId.ToString("D"),
            clientId.ToString("D"),
            SearchEntityType.Client.ToString(),
            entityId.ToString("D"),
            "Cliente Integração",
            "Cliente de teste",
            "cliente integração contabilidade",
            "Ativo",
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            $"/clients/{entityId}");
        var inaccessibleClient = document with
        {
            Id = $"Client_{Guid.NewGuid():N}",
            ClientId = inaccessibleClientId.ToString("D"),
            EntityId = inaccessibleClientId.ToString("D"),
            Title = "Cliente Integração sem atribuição",
            Url = $"/clients/{inaccessibleClientId}",
        };
        var otherOfficeClientId = Guid.NewGuid();
        var otherOfficeClient = document with
        {
            Id = $"Client_{Guid.NewGuid():N}",
            OfficeId = otherOfficeId.ToString("D"),
            ClientId = otherOfficeClientId.ToString("D"),
            EntityId = otherOfficeClientId.ToString("D"),
            Title = "Cliente Integração de outro escritório",
            Url = $"/clients/{otherOfficeClientId}",
        };

        await search.EnsureConfiguredAsync(CancellationToken.None);
        await search.UpsertAsync(
            [document, inaccessibleClient, otherOfficeClient],
            CancellationToken.None);
        var result = await search.SearchAsync(
            "integracao",
            SearchEntityType.Client,
            new SearchScope(officeId, [clientId]),
            0,
            20,
            CancellationToken.None);

        Assert.True(result.IsAvailable);
        Assert.Equal(1, result.TotalCount);
        var hit = Assert.Single(result.Hits);
        Assert.Equal(entityId, hit.EntityId);
        Assert.Equal(clientId, hit.ClientId);
    }

    [Fact]
    public void Search_outbox_tracks_retry_and_completion_without_losing_identity()
    {
        var occurredAt = DateTimeOffset.UtcNow;
        var entityId = Guid.NewGuid();
        var message = SearchIndexOutboxMessage.Create(
            SearchEntityType.ClientDocument,
            entityId,
            occurredAt);

        message.MarkFailed(new string('x', 1_200), occurredAt);

        Assert.Equal(SearchEntityType.ClientDocument, message.EntityType);
        Assert.Equal(entityId, message.EntityId);
        Assert.Equal(1, message.Attempts);
        Assert.Equal(1_000, message.LastError?.Length);
        Assert.True(message.NextAttemptAt > occurredAt);
        Assert.Null(message.ProcessedAt);

        message.MarkProcessed(occurredAt.AddMinutes(1));

        Assert.NotNull(message.ProcessedAt);
        Assert.Null(message.NextAttemptAt);
        Assert.Null(message.LastError);
    }

    [Fact]
    public async Task Search_scope_contains_only_clients_accessible_to_actor()
    {
        var officeId = Guid.NewGuid();
        var admin = new TeamMember(
            officeId,
            "admin@example.com",
            "Administrador",
            TeamRole.Admin,
            DateTimeOffset.UtcNow);
        var actor = new TeamMember(
            officeId,
            "analista@example.com",
            "Analista",
            TeamRole.Analyst,
            DateTimeOffset.UtcNow);
        var accessible = CreateClient(admin, "Cliente Permitido", "12.345.678/0001-95");
        var index = new RecordingSearchIndex();
        var handler = new SearchGlobalHandler(
            new StubClientRepository([accessible]),
            new StubTeamMemberRepository(actor),
            index);

        await handler.HandleAsync(
            actor.Id,
            new GlobalSearchQuery("cliente"),
            CancellationToken.None);

        var scope = Assert.IsType<SearchScope>(index.LastScope);
        Assert.Equal(officeId, scope.OfficeId);
        Assert.Equal(accessible.Id, Assert.Single(scope.ClientIds));
    }

    [Fact]
    public async Task Short_term_does_not_call_external_index()
    {
        var actor = new TeamMember(
            Guid.NewGuid(),
            "admin@example.com",
            "Administrador",
            TeamRole.Admin,
            DateTimeOffset.UtcNow);
        var index = new RecordingSearchIndex();
        var handler = new SearchGlobalHandler(
            new StubClientRepository([]),
            new StubTeamMemberRepository(actor),
            index);

        var page = await handler.HandleAsync(
            actor.Id,
            new GlobalSearchQuery("a"),
            CancellationToken.None);

        Assert.True(page.IsAvailable);
        Assert.Empty(page.Items);
        Assert.Null(index.LastScope);
    }

    [Fact]
    public async Task Search_unavailability_is_reported_without_failing_request()
    {
        var officeId = Guid.NewGuid();
        var actor = new TeamMember(
            officeId,
            "admin@example.com",
            "Administrador",
            TeamRole.Admin,
            DateTimeOffset.UtcNow);
        var client = CreateClient(actor, "Cliente Exemplo", "12.345.678/0001-95");
        var index = new RecordingSearchIndex
        {
            Response = new SearchIndexResponse(
                [],
                0,
                false,
                "Pesquisa temporariamente indisponível."),
        };
        var handler = new SearchGlobalHandler(
            new StubClientRepository([client]),
            new StubTeamMemberRepository(actor),
            index);

        var page = await handler.HandleAsync(
            actor.Id,
            new GlobalSearchQuery("folha"),
            CancellationToken.None);

        Assert.False(page.IsAvailable);
        Assert.Empty(page.Items);
        Assert.NotNull(page.UnavailableReason);
    }

    private static Client CreateClient(TeamMember actor, string name, string taxId) =>
        Client.Register(
            actor,
            actor,
            new ClientRegistrationData(
                EntityType.Company,
                taxId,
                name,
                name,
                ServiceScope.Services,
                "cliente@example.com",
                "31999999999",
                new DateOnly(2026, 10, 23)),
            new DateOnly(2026, 10, 23),
            DateTimeOffset.UtcNow);

    private sealed class RecordingSearchIndex : ISystemSearchIndex
    {
        public SearchScope? LastScope { get; private set; }
        public SearchIndexResponse Response { get; init; } = new([], 0, true);

        public Task EnsureConfiguredAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task UpsertAsync(
            IReadOnlyCollection<SearchIndexDocument> documents,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<SearchIndexResponse> SearchAsync(
            string term,
            SearchEntityType? entityType,
            SearchScope scope,
            int offset,
            int limit,
            CancellationToken cancellationToken)
        {
            LastScope = scope;
            return Task.FromResult(Response);
        }
    }

    private sealed class StubTeamMemberRepository(TeamMember actor) : ITeamMemberRepository
    {
        public Task<TeamMember?> GetAsync(Guid memberId, CancellationToken cancellationToken) =>
            Task.FromResult<TeamMember?>(memberId == actor.Id ? actor : null);

        public Task<IReadOnlyList<TeamMember>> ListByOfficeAsync(
            Guid officeId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TeamMember>>(
                actor.OfficeId == officeId ? [actor] : []);

        public Task<bool> AnyAsync(CancellationToken cancellationToken) =>
            Task.FromResult(true);

        public Task AddAsync(TeamMember member, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubClientRepository(IReadOnlyList<Client> accessible)
        : IClientRepository
    {
        public Task<IReadOnlyList<Client>> ListAccessibleAsync(
            Guid officeId,
            Guid userId,
            bool canAccessEntireOffice,
            CancellationToken cancellationToken) =>
            Task.FromResult(accessible);

        public Task AddAsync(Client client, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddContactAsync(
            ClientContact contact,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task AddPortalInvitationAsync(
            ClientPortalInvitation invitation,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Client?> GetAsync(Guid clientId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ClientPortalInvitation?> GetPortalInvitationByTokenHashAsync(
            string tokenHash,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> TaxIdExistsAsync(
            Guid officeId,
            EntityType entityType,
            string taxId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}

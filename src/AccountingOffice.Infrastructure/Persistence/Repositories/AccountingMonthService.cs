using System.Text.Json;
using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Accounting;
using AccountingOffice.Domain.Accounting;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class AccountingMonthService(AccountingOfficeDbContext db, IClientRepository clients,
    ITeamMemberRepository members, IApplicationClock clock) : IAccountingMonthService
{
    public async Task<AccountingMonthOverview> ReadAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: false, ct);
        var month = await db.Set<AccountingMonth>().AsNoTracking().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.Period == period, ct);
        var reviewer = month?.ReviewedById is { } reviewerId
            ? await db.TeamMembers.AsNoTracking().Where(member => member.Id == reviewerId && member.OfficeId == client.OfficeId)
                .Select(member => member.FullName).SingleOrDefaultAsync(ct)
            : null;
        var items = month is null ? [] : await Items(month).AsNoTracking()
            .OrderBy(row => row.ResolvedAt != null).ThenByDescending(row => row.OpenedAt).ThenBy(row => row.Id).ToArrayAsync(ct);
        var documents = await db.ClientDocuments.AsNoTracking()
            .Where(document => document.OfficeId == client.OfficeId && document.ClientId == client.Id
                && document.Competence == period
                && (document.Category == ClientDocumentCategory.Accounting || document.Category == ClientDocumentCategory.Financial))
            .OrderBy(document => document.Title).ThenBy(document => document.Id)
            .Select(document => new AccountingMonthDocument(document.Id, document.Title, document.Status)).ToArrayAsync(ct);
        var overview = new AccountingMonthOverview(month, reviewer, items, documents);
        return month is null ? overview : await ReadEvidenceAsync(client, month, overview, ct);
    }

    public async Task OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: true, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO accounting_months ("ClientId", "Period", "OpenedById", "OpenedAt")
            VALUES ({client.Id}, {period}, {actorId}, {clock.UtcNow})
            ON CONFLICT ("ClientId", "Period") DO NOTHING
            """, ct);
    }

    public Task SetChecklistItemAsync(Guid actorId, Guid clientId, DateOnly period, AccountingChecklist item, bool completed,
        CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, (_, month) =>
        {
            month.SetChecklistItem(item, completed);
            return Task.CompletedTask;
        }, ct);

    public Task AddItemAsync(Guid actorId, Guid clientId, DateOnly period, string? title, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (_, month) =>
        {
            var item = AccountingMonthItem.Open(month, title, actorId, clock.UtcNow);
            if (!await Items(month).AnyAsync(row => row.ResolvedAt == null && row.Title == item.Title, ct))
                db.Set<AccountingMonthItem>().Add(item);
        }, ct);

    public Task ResolveItemAsync(Guid actorId, Guid clientId, DateOnly period, Guid itemId, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (_, month) =>
        {
            var item = await Items(month).SingleOrDefaultAsync(row => row.Id == itemId, ct)
                ?? throw new DomainNotFoundException("Pendência contábil não encontrada nesta competência.");
            if (item.ResolvedAt is null)
            {
                month.EnsureOpen();
                item.Resolve(actorId, clock.UtcNow);
            }
        }, ct);

    public Task ReviewAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (_, month) =>
        {
            var hasOpenItems = await Items(month).AnyAsync(row => row.ResolvedAt == null, ct);
            month.Review(hasOpenItems, actorId, clock.UtcNow);
        }, ct);

    public Task LinkEvidenceAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, Guid versionId,
        CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (client, month) =>
        {
            if (evidenceId == Guid.Empty || versionId == Guid.Empty)
                throw new DomainValidationException("Selecione a versão do comprovante.");

            var evidence = Evidence(month);
            var prior = await evidence.AsNoTracking().SingleOrDefaultAsync(row => row.Id == evidenceId, ct);
            if (prior is not null)
            {
                if (prior.VersionId != versionId)
                    throw new DomainConflictException("Atualize a página para vincular outro comprovante.");
                return;
            }

            month.EnsureOpen();
            if (await evidence.AnyAsync(row => row.VersionId == versionId && row.RemovedAt == null, ct))
                return;

            var document = await (from version in db.Set<ClientDocumentVersion>().AsNoTracking()
                join file in db.ClientDocuments.AsNoTracking() on version.DocumentId equals file.Id
                where version.Id == versionId && file.OfficeId == client.OfficeId && file.ClientId == month.ClientId
                    && file.Competence == month.Period
                    && (file.Category == ClientDocumentCategory.Accounting || file.Category == ClientDocumentCategory.Financial)
                select file.Title).SingleOrDefaultAsync(ct)
                ?? throw new DomainValidationException("Selecione um comprovante contábil ou financeiro deste cliente e mês.");
            db.Set<AccountingMonthEvidence>().Add(AccountingMonthEvidence.Link(month, evidenceId,
                versionId, document, actorId, clock.UtcNow));
        }, ct);

    public Task RemoveEvidenceAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (_, month) =>
        {
            var evidence = await Evidence(month).SingleOrDefaultAsync(row => row.Id == evidenceId, ct)
                ?? throw new DomainNotFoundException("Comprovante não encontrado nesta competência.");
            evidence.Remove(month, actorId, clock.UtcNow);
        }, ct);

    public async Task<TrialBalanceOverview> ReadTrialBalanceAsync(Guid actorId, Guid clientId, DateOnly period,
        CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: false, ct);
        if (!await db.Set<AccountingMonth>().AnyAsync(row => row.ClientId == client.Id && row.Period == period, ct))
            return new TrialBalanceOverview(false, []);

        var accounts = await db.Database.SqlQuery<TrialBalanceRow>($"""
            WITH movements AS (
                SELECT side.code,
                    SUM(side.debit - side.credit) FILTER (WHERE entry."Period" < {period}) AS opening,
                    SUM(side.debit) FILTER (WHERE entry."Period" = {period}) AS debits,
                    SUM(side.credit) FILTER (WHERE entry."Period" = {period}) AS credits
                FROM journal_entries entry
                CROSS JOIN LATERAL (
                    VALUES (entry."DebitCode", entry."Amount", 0::numeric),
                           (entry."CreditCode", 0::numeric, entry."Amount")
                ) AS side(code, debit, credit)
                WHERE entry."ClientId" = {client.Id} AND entry."Period" <= {period}
                GROUP BY side.code
            )
            SELECT account."Code", account."Name", account."Group" AS "AccountGroup", account."IsActive",
                COALESCE(movements.opening, 0) AS "OpeningNetDebit",
                COALESCE(movements.debits, 0) AS "Debits",
                COALESCE(movements.credits, 0) AS "Credits"
            FROM ledger_accounts account
            LEFT JOIN movements ON movements.code = account."Code"
            WHERE account."ClientId" = {client.Id}
            ORDER BY account."Group", account."Code"
            """).ToArrayAsync(ct);
        return new TrialBalanceOverview(true, accounts);
    }

    public async Task<JournalOverview> ReadJournalAsync(Guid actorId, Guid clientId, DateOnly period, string? accountCode, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: false, ct);
        var month = await db.Set<AccountingMonth>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.ClientId == client.Id && row.Period == period, ct);
        if (month is null)
            return new JournalOverview(null, [], [], []);

        var entries = await JournalEntries(month).AsNoTracking().OrderByDescending(row => row.EntryDate)
            .ThenByDescending(row => row.CreatedAt).ThenBy(row => row.Id).ToArrayAsync(ct);
        var accounts = await db.Set<LedgerAccount>().AsNoTracking().Where(row => row.ClientId == client.Id)
            .OrderBy(row => row.Code).ToArrayAsync(ct);
        var evidence = await Evidence(month).AsNoTracking().OrderBy(row => row.DocumentTitle).ThenBy(row => row.Id)
            .ToArrayAsync(ct);
        var overview = new JournalOverview(month, entries, accounts, evidence);
        if (accountCode is null || !accounts.Any(account => account.Code == accountCode))
            return overview;

        var opening = await db.Set<JournalEntry>().Where(row => row.ClientId == client.Id && row.Period < period
                && (row.DebitCode == accountCode || row.CreditCode == accountCode))
            .SumAsync(row => row.DebitCode == accountCode ? row.Amount : -row.Amount, ct);
        return overview with { AccountBalance = JournalAccountBalance.From(accountCode, opening, entries) };
    }

    public Task RecordJournalEntryAsync(Guid actorId, Guid clientId, DateOnly period, JournalEntryDraft draft,
        CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (_, month) =>
        {
            var entry = JournalEntry.Create(month, draft.Id, draft.Date, draft.Description, draft.DebitCode,
                draft.CreditCode, draft.Amount, draft.EvidenceId, actorId, clock.UtcNow);
            var existing = await JournalEntries(month).AsNoTracking().SingleOrDefaultAsync(row => row.Id == entry.Id, ct);
            if (existing is not null)
            {
                if (existing.ReversesId is not null || existing.CreatedById != actorId || existing.EntryDate != entry.EntryDate
                    || existing.Description != entry.Description || existing.DebitCode != entry.DebitCode
                    || existing.CreditCode != entry.CreditCode || existing.Amount != entry.Amount
                    || existing.EvidenceId != entry.EvidenceId)
                    throw new DomainConflictException("Atualize a página para registrar outro lançamento.");
                return;
            }

            month.EnsureOpen();
            var accounts = await db.Set<LedgerAccount>().FromSqlInterpolated($"""
                SELECT * FROM ledger_accounts
                WHERE "ClientId" = {month.ClientId} AND "Code" IN ({entry.DebitCode}, {entry.CreditCode})
                ORDER BY "Code" FOR SHARE
                """).AsNoTracking().ToListAsync(ct);
            if (accounts.Count != 2 || accounts.Any(account => !account.IsActive))
                throw new DomainValidationException("Selecione duas contas ativas do plano deste cliente.");

            if (entry.EvidenceId is { } evidenceId
                && !await Evidence(month).AnyAsync(row => row.Id == evidenceId && row.RemovedAt == null, ct))
                throw new DomainValidationException("Selecione um comprovante vinculado à competência deste cliente.");

            db.Set<JournalEntry>().Add(entry);
        }, ct);

    public Task ReverseJournalEntryAsync(Guid actorId, Guid clientId, DateOnly period, Guid originalId,
        DateOnly reversalDate, string? reason, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (_, month) =>
        {
            var entries = JournalEntries(month).AsNoTracking();
            var original = await entries.SingleOrDefaultAsync(row => row.Id == originalId, ct)
                ?? throw new DomainNotFoundException("Lançamento original não encontrado nesta competência.");
            var reversal = original.Reverse(month, Guid.NewGuid(), reversalDate, reason, actorId, clock.UtcNow);
            var existing = await entries.SingleOrDefaultAsync(row => row.ReversesId == originalId, ct);
            if (existing is not null)
            {
                if (existing.CreatedById != actorId || existing.EntryDate != reversal.EntryDate
                    || existing.Description != reversal.Description)
                    throw new DomainConflictException("Este lançamento já foi estornado.");
                return;
            }

            month.EnsureOpen();
            db.Set<JournalEntry>().Add(reversal);
        }, ct);

    private IQueryable<JournalEntry> JournalEntries(AccountingMonth month) =>
        db.Set<JournalEntry>().Where(row => row.ClientId == month.ClientId && row.Period == month.Period);

    private IQueryable<AccountingMonthEvidence> Evidence(AccountingMonth month) =>
        db.Set<AccountingMonthEvidence>().Where(row => row.ClientId == month.ClientId && row.Period == month.Period);

    private async Task<AccountingMonthOverview> ReadEvidenceAsync(Client client, AccountingMonth month,
        AccountingMonthOverview overview, CancellationToken ct)
    {
        var monthlyEvidence = Evidence(month);
        var options = month.ReviewedAt is not null ? [] : await (
            from file in db.ClientDocuments.AsNoTracking()
            join version in db.Set<ClientDocumentVersion>().AsNoTracking() on file.Id equals version.DocumentId
            where file.OfficeId == client.OfficeId && file.ClientId == client.Id && file.Competence == month.Period
                && (file.Category == ClientDocumentCategory.Accounting || file.Category == ClientDocumentCategory.Financial)
                && !db.Set<ClientDocumentVersion>().Any(row => row.DocumentId == file.Id && row.Number > version.Number)
                && !monthlyEvidence.Any(row => row.VersionId == version.Id && row.RemovedAt == null)
            orderby file.Title, version.Id
            select new AccountingEvidenceOption(version.Id, version.Number, file.Title)).ToArrayAsync(ct);
        var entries = await (
            from row in monthlyEvidence.AsNoTracking()
            join version in db.Set<ClientDocumentVersion>().AsNoTracking() on row.VersionId equals version.Id
            join file in db.ClientDocuments.AsNoTracking() on version.DocumentId equals file.Id
            join linker in db.TeamMembers.AsNoTracking() on row.LinkedById equals linker.Id
            join remover in db.TeamMembers.AsNoTracking() on row.RemovedById equals (Guid?)remover.Id into removers
            from remover in removers.DefaultIfEmpty()
            where file.OfficeId == client.OfficeId && file.ClientId == client.Id
            orderby row.RemovedAt != null, row.LinkedAt descending, row.Id
            select new AccountingEvidenceEntry(row, version.DocumentId, version.Number, linker.FullName,
                remover == null ? null : remover.FullName)).ToArrayAsync(ct);
        return overview with { EvidenceOptions = options, Evidence = entries };
    }

    public async Task<ResultClassification> ReadClassificationAsync(Guid actorId, Guid clientId, DateOnly period,
        CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: false, ct);
        return await LatestClassificationAsync(client.Id, period, ct);
    }

    private sealed record ClassificationRow(int Revision, string Payload);

    private async Task<ResultClassification> LatestClassificationAsync(Guid clientId, DateOnly period, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<ClassificationRow>($"""
            SELECT "Revision", "Categories"::text AS "Payload" FROM result_classifications
            WHERE "ClientId" = {clientId} AND "Period" = {period}
            ORDER BY "Revision" DESC LIMIT 1
            """).ToListAsync(ct);
        var latest = rows.SingleOrDefault();
        if (latest is null)
            return new(0, new Dictionary<string, ResultCategory>());

        var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(latest.Payload)
            ?? throw new InvalidOperationException("Classificação da DRE inválida.");
        return new(latest.Revision, saved.ToDictionary(pair => pair.Key, pair => Enum.Parse<ResultCategory>(pair.Value)));
    }

    public Task SaveClassificationAsync(Guid actorId, Guid clientId, DateOnly period, int expectedRevision,
        IReadOnlyDictionary<string, ResultCategory> categories, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (client, month) =>
        {
            month.EnsureOpen();

            var latest = await LatestClassificationAsync(client.Id, period, ct);
            if (latest.Revision != expectedRevision)
                throw new DomainConflictException("Outra versão da classificação foi salva. Recarregue a competência.");

            var result = AccountingPeriodResult.From(await ReadTrialBalanceAsync(actorId, client.Id, period, ct));
            var codes = result.Revenues.Concat(result.CostsAndExpenses).Select(account => account.Code).ToHashSet();
            if (codes.Count == 0 || !codes.SetEquals(categories.Keys) || categories.Values.Any(value => !Enum.IsDefined(value)))
                throw new DomainValidationException("Confira as contas com movimento e classifique todas as contas do mês.");

            if (latest.Categories.Count == categories.Count &&
                categories.All(pair => latest.Categories.TryGetValue(pair.Key, out var saved) && saved == pair.Value))
                return;

            var json = JsonSerializer.Serialize(categories.ToDictionary(pair => pair.Key, pair => pair.Value.ToString()));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO result_classifications ("ClientId", "Period", "Revision", "Categories", "CreatedById", "CreatedAt")
                VALUES ({client.Id}, {period}, {latest.Revision + 1}, CAST({json} AS jsonb), {actorId}, {clock.UtcNow})
                """, ct);
        }, ct);

    public async Task<MicroMapping> ReadMicroMappingAsync(Guid actorId, Guid clientId, DateOnly period,
        ReportingFramework framework, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: false, ct);
        return await LatestMicroMappingAsync(client.Id, period, framework, ct);
    }

    private async Task<MicroMapping> LatestMicroMappingAsync(Guid clientId, DateOnly period, ReportingFramework framework, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<ClassificationRow>($"""
            SELECT "Revision", "Lines"::text AS "Payload" FROM simplified_statement_mappings
            WHERE "ClientId" = {clientId} AND "Period" = {period} AND "Framework" = {framework.ToString()}
            ORDER BY "Revision" DESC LIMIT 1
            """).ToListAsync(ct);
        var latest = rows.SingleOrDefault();
        if (latest is null)
            return new(0, new Dictionary<string, MicroLine>());

        var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(latest.Payload)
            ?? throw new InvalidOperationException("Classificação da DRE inválida.");
        return new(latest.Revision, saved.ToDictionary(pair => pair.Key, pair => Enum.Parse<MicroLine>(pair.Value)));
    }

    public Task SaveMicroMappingAsync(Guid actorId, Guid clientId, DateOnly period, int expectedRevision,
        IReadOnlyDictionary<string, MicroLine> lines, ReportingFramework framework, CancellationToken ct) =>
        WriteAsync(actorId, clientId, period, async (client, month) =>
        {
            month.EnsureOpen();
            var timeline = await LoadFrameworksAsync(client.Id, ct);
            if (framework is not (ReportingFramework.Tg1000 or ReportingFramework.Tg1001 or ReportingFramework.Tg1002) || timeline.At(period)?.Model != framework)
                throw new DomainConflictException("Confira o modelo vigente antes de salvar as rubricas da DRE.");

            var latest = await LatestMicroMappingAsync(client.Id, period, framework, ct);
            if (latest.Revision != expectedRevision)
                throw new DomainConflictException("Outra versão da classificação foi salva. Recarregue a competência.");

            var result = AccountingPeriodResult.From(await ReadTrialBalanceAsync(actorId, client.Id, period, ct));
            var codes = result.Revenues.Concat(result.CostsAndExpenses).Select(account => account.Code).ToHashSet();
            if (codes.Count == 0 || !codes.SetEquals(lines.Keys) || lines.Values.Any(value => !MicroStatement.Supports(framework, value)))
                throw new DomainValidationException("Confira as contas com movimento e classifique todas as contas do mês.");

            if (latest.Lines.Count == lines.Count &&
                lines.All(pair => latest.Lines.TryGetValue(pair.Key, out var saved) && saved == pair.Value))
                return;

            var json = JsonSerializer.Serialize(lines.ToDictionary(pair => pair.Key, pair => pair.Value.ToString()));
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO simplified_statement_mappings ("ClientId", "Period", "Framework", "Revision", "Lines", "CreatedById", "CreatedAt")
                VALUES ({client.Id}, {period}, {framework.ToString()}, {latest.Revision + 1}, CAST({json} AS jsonb), {actorId}, {clock.UtcNow})
                """, ct);
        }, ct);

    public async Task<FrameworkTimeline> ReadFrameworksAsync(Guid actorId, Guid clientId, DateOnly period,
        CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: false, ct);
        return await LoadFrameworksAsync(client.Id, ct);
    }

    private async Task<FrameworkTimeline> LoadFrameworksAsync(Guid clientId, CancellationToken ct)
    {
        var changes = await db.Database.SqlQuery<FrameworkChange>($"""
            SELECT "Revision", "EffectiveFrom", "Framework" FROM reporting_frameworks
            WHERE "ClientId" = {clientId} ORDER BY "Revision" DESC
            """).ToListAsync(ct);
        return new(changes);
    }

    public async Task SaveFrameworkAsync(Guid actorId, Guid clientId, DateOnly period, int expectedRevision,
        ReportingFramework framework, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: true, ct);
        if (!Enum.IsDefined(framework))
            throw new DomainValidationException("Escolha um modelo contábil válido.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize changes across different effective months of this client.
        await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM clients WHERE "Id" = {client.Id} FOR UPDATE
            """).ToListAsync(ct);
        var timeline = await LoadFrameworksAsync(client.Id, ct);
        if (timeline.Revision != expectedRevision)
            throw new DomainConflictException("O histórico de modelos mudou. Recarregue a página.");

        var end = timeline.NextAfter(period) ?? DateOnly.MaxValue;
        var affected = await db.Set<AccountingMonth>().FromSqlInterpolated($"""
            SELECT * FROM accounting_months WHERE "ClientId" = {client.Id}
            AND "Period" >= {period} AND "Period" < {end} ORDER BY "Period" FOR UPDATE
            """).AsNoTracking().ToListAsync(ct);
        if (!affected.Any(month => month.Period == period))
            throw new DomainNotFoundException("Abra a competência inicial primeiro.");
        if (affected.Any(month => month.ReviewedAt is not null))
            throw new DomainConflictException("A alteração afetaria uma competência revisada.");

        if (timeline.At(period)?.Model != framework)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO reporting_frameworks ("ClientId", "EffectiveFrom", "Revision", "Framework", "CreatedById", "CreatedAt")
                VALUES ({client.Id}, {period}, {timeline.Revision + 1}, {framework.ToString()}, {actorId}, {clock.UtcNow})
                """, ct);
        await transaction.CommitAsync(ct);
    }

    private async Task WriteAsync(Guid actorId, Guid clientId, DateOnly period, Func<Client, AccountingMonth, Task> apply,
        CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, period, write: true, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var locked = await db.Set<AccountingMonth>().FromSqlInterpolated($"""
            SELECT * FROM accounting_months WHERE "ClientId" = {client.Id} AND "Period" = {period} FOR UPDATE
            """).ToListAsync(ct);
        var month = locked.SingleOrDefault()
            ?? throw new DomainNotFoundException("Abra a competência contábil primeiro.");
        await apply(client, month);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private IQueryable<AccountingMonthItem> Items(AccountingMonth month) =>
        db.Set<AccountingMonthItem>().Where(item => item.ClientId == month.ClientId && item.Period == month.Period);

    private async Task<Client> AuthorizeAsync(Guid actorId, Guid clientId, DateOnly period, bool write, CancellationToken ct)
    {
        if (period.Day != 1)
            throw new DomainValidationException("Informe uma competência mensal.");
        var actor = await members.GetAsync(actorId, ct)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, ct)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (write)
            client.EnsureCanChange(actor);
        else
            client.EnsureCanView(actor);
        return client;
    }
}

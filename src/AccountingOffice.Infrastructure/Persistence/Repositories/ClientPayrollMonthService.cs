using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Payroll;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Payroll;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class ClientPayrollMonthService(
    AccountingOfficeDbContext db,
    IClientRepository clients,
    ITeamMemberRepository members,
    IApplicationClock clock) : IClientPayrollMonthService
{
    public async Task<IReadOnlyList<PayrollMonthSnapshot>> ListAsync(
        Guid actorId, Guid clientId, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanView(actor);
        var months = await (
            from month in db.Set<PayrollMonth>().AsNoTracking()
            join opener in db.TeamMembers.AsNoTracking() on month.OpenedById equals opener.Id
            join processor in db.TeamMembers.AsNoTracking() on month.ProcessedById equals (Guid?)processor.Id into processors
            from processor in processors.DefaultIfEmpty()
            join closer in db.TeamMembers.AsNoTracking() on month.ClosedById equals (Guid?)closer.Id into closers
            from closer in closers.DefaultIfEmpty()
            where month.ClientId == client.Id
            orderby month.Period descending
            select new PayrollMonthSnapshot(month.Period, opener.FullName, month.OpenedAt,
                processor == null ? null : processor.FullName, month.ProcessedAt, month.ExternalReference,
                closer == null ? null : closer.FullName, month.ClosedAt))
            .ToArrayAsync(cancellationToken);
        if (months.Length == 0)
        {
            return months;
        }

        var items = await (
            from item in db.Set<PayrollMonthItem>().AsNoTracking()
            join opener in db.TeamMembers.AsNoTracking() on item.OpenedById equals opener.Id
            join resolver in db.TeamMembers.AsNoTracking() on item.ResolvedById equals (Guid?)resolver.Id into resolvers
            from resolver in resolvers.DefaultIfEmpty()
            where item.ClientId == client.Id
            orderby item.ResolvedAt != null, item.OpenedAt descending, item.Id
            select new PayrollMonthItemSnapshot(item.Id, item.Period, item.Title, opener.FullName, item.OpenedAt,
                resolver == null ? null : resolver.FullName, item.ResolvedAt))
            .ToArrayAsync(cancellationToken);
        var byPeriod = items.ToLookup(item => item.Period);
        var documents = await (
            from link in db.Set<PayrollMonthDocument>().AsNoTracking()
            join version in db.Set<ClientDocumentVersion>().AsNoTracking() on link.VersionId equals version.Id
            join document in db.ClientDocuments.AsNoTracking() on version.DocumentId equals document.Id
            join linker in db.TeamMembers.AsNoTracking() on link.LinkedById equals linker.Id
            join remover in db.TeamMembers.AsNoTracking() on link.RemovedById equals (Guid?)remover.Id into removers
            from remover in removers.DefaultIfEmpty()
            where link.ClientId == client.Id && document.ClientId == client.Id && document.OfficeId == client.OfficeId
            orderby link.RemovedAt != null, link.LinkedAt descending, link.Id
            select new PayrollMonthDocumentSnapshot(link.Id, link.Period, document.Id, version.Id, version.Number,
                document.Title, link.Kind, linker.FullName, link.LinkedAt,
                remover == null ? null : remover.FullName, link.RemovedAt))
            .ToArrayAsync(cancellationToken);
        var documentsByPeriod = documents.ToLookup(document => document.Period);
        return months.Select(month => month with
        {
            Items = byPeriod[month.Period].ToArray(),
            Documents = documentsByPeriod[month.Period].ToArray(),
        }).ToArray();
    }

    public async Task<bool> OpenAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken cancellationToken)
    {
        ValidatePeriod(period);
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanChange(actor);
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payroll_months ("ClientId", "Period", "OpenedById", "OpenedAt")
            VALUES ({client.Id}, {period}, {actor.Id}, {clock.UtcNow})
            ON CONFLICT ("ClientId", "Period") DO NOTHING
            """, cancellationToken);
        return inserted == 1;
    }

    public async Task<bool> RecordProcessingAsync(RecordPayrollProcessingCommand command, CancellationToken cancellationToken)
    {
        ValidatePeriod(command.Period);
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        var reference = string.IsNullOrWhiteSpace(command.Reference) ? null : command.Reference.Trim();
        if (reference?.Length > 120)
        {
            throw new DomainValidationException("A referência do processamento deve ter no máximo 120 caracteres.");
        }

        await using var transaction = await BeginOpenMonthWriteAsync(client.Id, command.Period,
            "Abra a competência antes de registrar o processamento.", cancellationToken);
        var months = db.Set<PayrollMonth>().Where(row => row.ClientId == client.Id && row.Period == command.Period);
        var now = clock.UtcNow;
        var updated = await months.Where(row => row.ProcessedAt == null).ExecuteUpdateAsync(setters => setters
            .SetProperty(row => row.ProcessedAt, (DateTimeOffset?)now)
            .SetProperty(row => row.ProcessedById, (Guid?)actor.Id)
            .SetProperty(row => row.ExternalReference, reference), cancellationToken);
        if (updated == 1)
        {
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        var existing = await months.AsNoTracking().SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainNotFoundException("Abra a competência antes de registrar o processamento.");
        if (existing.ExternalReference != reference)
        {
            throw new DomainConflictException("O processamento desta competência já foi registrado com outra referência.");
        }

        return false;
    }

    public async Task<bool> AddItemAsync(AddPayrollItemCommand command, CancellationToken cancellationToken)
    {
        ValidatePeriod(command.Period);
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        var title = command.Title?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 180)
        {
            throw new DomainValidationException("Informe uma descrição da pendência com até 180 caracteres.");
        }

        await using var transaction = await BeginOpenMonthWriteAsync(client.Id, command.Period,
            "Abra a competência antes de registrar pendências.", cancellationToken);
        var added = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payroll_month_items ("Id", "ClientId", "Period", "Title", "OpenedById", "OpenedAt")
            VALUES ({Guid.NewGuid()}, {client.Id}, {command.Period}, {title}, {actor.Id}, {clock.UtcNow})
            ON CONFLICT ("ClientId", "Period", "Title") DO NOTHING
            """, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return added == 1;
    }

    public async Task<bool> ResolveItemAsync(ResolvePayrollItemCommand command, CancellationToken cancellationToken)
    {
        ValidatePeriod(command.Period);
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await BeginOpenMonthWriteAsync(client.Id, command.Period,
            "Pendência não encontrada nesta competência.", cancellationToken);
        var items = db.Set<PayrollMonthItem>().Where(item => item.ClientId == client.Id
            && item.Period == command.Period && item.Id == command.ItemId);
        var now = clock.UtcNow;
        var updated = await items.Where(item => item.ResolvedAt == null).ExecuteUpdateAsync(setters => setters
            .SetProperty(item => item.ResolvedAt, (DateTimeOffset?)now)
            .SetProperty(item => item.ResolvedById, (Guid?)actor.Id), cancellationToken);
        if (updated == 1)
        {
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        if (!await items.AnyAsync(cancellationToken))
        {
            throw new DomainNotFoundException("Pendência não encontrada nesta competência.");
        }

        return false;
    }

    public async Task<bool> LinkDocumentAsync(LinkPayrollMonthDocumentCommand command, CancellationToken cancellationToken)
    {
        ValidatePeriod(command.Period);
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        if (!Enum.IsDefined(command.Kind))
        {
            throw new DomainValidationException("Selecione recibo ou guia.");
        }

        var kind = command.Kind.ToString();
        var category = ClientDocumentCategory.Payroll.ToString();
        await using var transaction = await BeginOpenMonthWriteAsync(client.Id, command.Period,
            "Abra a competência antes de vincular recibos ou guias.", cancellationToken);
        var added = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO payroll_month_documents ("Id", "ClientId", "Period", "VersionId", "Kind", "LinkedById", "LinkedAt")
            SELECT {Guid.NewGuid()}, m."ClientId", m."Period", v."Id", {kind}, {actor.Id}, {clock.UtcNow}
            FROM payroll_months m
            JOIN client_documents d ON d."ClientId" = m."ClientId"
            JOIN client_document_versions v ON v."DocumentId" = d."Id"
            WHERE m."ClientId" = {client.Id} AND m."Period" = {command.Period}
                AND d."OfficeId" = {client.OfficeId} AND d."Category" = {category}
                AND date_trunc('month', d."Competence"::timestamp)::date = m."Period" AND v."Id" = {command.VersionId}
            ON CONFLICT ("ClientId", "Period", "VersionId") WHERE "RemovedAt" IS NULL DO NOTHING
            """, cancellationToken);
        if (added == 1)
        {
            await transaction.CommitAsync(cancellationToken);
            return true;
        }

        var existing = await db.Set<PayrollMonthDocument>().AsNoTracking().SingleOrDefaultAsync(
            link => link.ClientId == client.Id && link.Period == command.Period
                && link.VersionId == command.VersionId && link.RemovedAt == null, cancellationToken);
        if (existing is null)
        {
            throw new DomainValidationException("Selecione uma versão de documento de Departamento pessoal deste cliente e mês.");
        }
        if (existing.Kind != command.Kind)
        {
            throw new DomainConflictException("Essa versão já foi vinculada com outro tipo nesta competência.");
        }

        return false;
    }

    public async Task<bool> UnlinkDocumentAsync(UnlinkPayrollMonthDocumentCommand command, CancellationToken cancellationToken)
    {
        ValidatePeriod(command.Period);
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await BeginOpenMonthWriteAsync(client.Id, command.Period,
            "Vínculo de documento não encontrado nesta competência.", cancellationToken);
        var links = db.Set<PayrollMonthDocument>().Where(link => link.Id == command.LinkId
            && link.ClientId == client.Id && link.Period == command.Period);
        var now = clock.UtcNow;
        var updated = await links.Where(link => link.RemovedAt == null).ExecuteUpdateAsync(setters => setters
            .SetProperty(link => link.RemovedAt, (DateTimeOffset?)now)
            .SetProperty(link => link.RemovedById, (Guid?)actor.Id), cancellationToken);
        if (updated == 1)
        {
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        if (!await links.AnyAsync(cancellationToken))
        {
            throw new DomainNotFoundException("Vínculo de documento não encontrado nesta competência.");
        }

        return false;
    }

    public async Task<bool> CloseAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken cancellationToken)
    {
        ValidatePeriod(period);
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var month = await ReadLockedMonthAsync(client.Id, period, cancellationToken)
            ?? throw new DomainNotFoundException("Competência da folha não encontrada.");
        if (month.ClosedAt is not null)
        {
            return false;
        }
        if (month.ProcessedAt is null)
        {
            throw new DomainConflictException("Registre o processamento externo antes de fechar a competência.");
        }
        if (await db.Set<PayrollMonthItem>().AnyAsync(row => row.ClientId == client.Id
                && row.Period == period && row.ResolvedAt == null, cancellationToken))
        {
            throw new DomainConflictException("Resolva as pendências antes de fechar a competência.");
        }

        var now = clock.UtcNow;
        await db.Set<PayrollMonth>().Where(row => row.ClientId == client.Id && row.Period == period)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.ClosedAt, (DateTimeOffset?)now)
                .SetProperty(row => row.ClosedById, (Guid?)actor.Id), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<IDbContextTransaction> BeginOpenMonthWriteAsync(
        Guid clientId, DateOnly period, string missingMessage, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var month = await ReadLockedMonthAsync(clientId, period, cancellationToken)
                ?? throw new DomainNotFoundException(missingMessage);
            if (month.ClosedAt is not null)
            {
                throw new DomainConflictException("A competência está fechada e pode ser consultada.");
            }

            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private async Task<PayrollMonth?> ReadLockedMonthAsync(Guid clientId, DateOnly period, CancellationToken cancellationToken)
    {
        // All edits lock the same row before touching the month's records.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM payroll_months WHERE "ClientId" = {clientId} AND "Period" = {period} FOR UPDATE
            """, cancellationToken);
        return await db.Set<PayrollMonth>().AsNoTracking().SingleOrDefaultAsync(
            row => row.ClientId == clientId && row.Period == period, cancellationToken);
    }

    private async Task<(TeamMember Actor, Client Client)> LoadAccessAsync(
        Guid actorId, Guid clientId, CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(clientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        return (actor, client);
    }

    private static void ValidatePeriod(DateOnly period)
    {
        if (period.Day != 1)
        {
            throw new DomainValidationException("Informe uma competência mensal.");
        }
    }
}

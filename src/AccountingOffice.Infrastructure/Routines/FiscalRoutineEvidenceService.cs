using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalRoutineEvidenceService(AccountingOfficeDbContext db, IClientRepository clients,
    ITeamMemberRepository members, IApplicationClock clock) : IFiscalRoutineEvidenceService
{
    public async Task<FiscalRoutineEvidenceOverview> GetAsync(Guid actorId, Guid clientId, DateOnly period, CancellationToken ct)
    {
        var client = await AuthorizeAsync(actorId, clientId, write: false, ct);
        var routine = await Find(client, period).AsNoTracking().SingleOrDefaultAsync(ct);
        if (routine is null) return new(false, false, [], []);

        var candidates = await (from document in db.ClientDocuments.AsNoTracking()
            join version in db.Set<ClientDocumentVersion>().AsNoTracking() on document.Id equals version.DocumentId
            where document.OfficeId == client.OfficeId && document.ClientId == client.Id
                && document.Category == ClientDocumentCategory.Fiscal && document.Competence == period
                && !db.Set<ClientDocumentVersion>().Any(other => other.DocumentId == document.Id && other.Number > version.Number)
            orderby document.Title, document.Id
            select new FiscalRoutineEvidenceCandidate(document.Id, document.Title, version.Id, version.Number)).ToArrayAsync(ct);
        var entries = await (from evidence in db.Set<FiscalRoutineEvidence>().AsNoTracking()
            join version in db.Set<ClientDocumentVersion>().AsNoTracking() on evidence.VersionId equals version.Id
            join document in db.ClientDocuments.AsNoTracking() on version.DocumentId equals document.Id
            where evidence.RoutineId == routine.Id && document.OfficeId == client.OfficeId && document.ClientId == client.Id
            orderby evidence.RecordedAt descending, evidence.Id descending
            select new { Evidence = evidence, DocumentId = document.Id, document.Title, Number = version.Number,
                Matches = document.Category == ClientDocumentCategory.Fiscal && document.Competence == period }).ToArrayAsync(ct);
        var team = await members.ListByOfficeAsync(client.OfficeId, ct);
        var names = team.ToDictionary(member => member.Id, member => member.FullName);
        return new(true, routine.IsComplete, candidates, entries.Select(row => new FiscalRoutineEvidenceSnapshot(
            row.Evidence.Id, row.DocumentId, row.Title, row.Evidence.VersionId, row.Number,
            names.GetValueOrDefault(row.Evidence.RecordedById) ?? "Membro indisponível", row.Evidence.RecordedAt,
            row.Evidence.RemovedById is { } removedBy ? names.GetValueOrDefault(removedBy) ?? "Membro indisponível" : null,
            row.Evidence.RemovedAt, row.Matches)).ToArray());
    }

    public async Task RecordAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, Guid versionId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var operationKey = FormattableString.Invariant($"fiscal-evidence:{evidenceId:D}");
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({operationKey}, 0))", ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        if (evidenceId == Guid.Empty || versionId == Guid.Empty)
            throw new DomainValidationException("Atualize a página para registrar a evidência.");
        var existing = await db.Set<FiscalRoutineEvidence>().SingleOrDefaultAsync(item => item.Id == evidenceId, ct);
        if (existing is not null)
        {
            if (existing.RoutineId != routine.Id || existing.VersionId != versionId || existing.RecordedById != actorId)
                throw new DomainConflictException("Atualize a página para registrar outra evidência.");
        }
        else if (!await db.Set<FiscalRoutineEvidence>().AnyAsync(item => item.RoutineId == routine.Id
            && item.VersionId == versionId && item.RemovedAt == null, ct))
        {
            var selected = await (from document in db.ClientDocuments.AsNoTracking()
                join version in db.Set<ClientDocumentVersion>().AsNoTracking() on document.Id equals version.DocumentId
                where version.Id == versionId && document.OfficeId == client.OfficeId && document.ClientId == client.Id
                select new { Document = document, Version = version }).SingleOrDefaultAsync(ct)
                ?? throw new DomainValidationException("Selecione uma versão de documento fiscal desta competência e cliente.");
            var evidence = FiscalRoutineEvidence.Record(evidenceId, routine, selected.Document, selected.Version, actorId, clock.UtcNow);
            db.Set<FiscalRoutineEvidence>().Add(evidence);
            Audit(client, routine, actorId, "fiscal_routine.evidence_recorded", evidence, evidence.RecordedAt);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task WithdrawAsync(Guid actorId, Guid clientId, DateOnly period, Guid evidenceId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(clientId, period, ct);
        var client = await AuthorizeAsync(actorId, clientId, write: true, ct);
        var routine = await Find(client, period).SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        var evidence = await db.Set<FiscalRoutineEvidence>().SingleOrDefaultAsync(item => item.Id == evidenceId
            && item.RoutineId == routine.Id, ct) ?? throw new DomainNotFoundException("Evidência não encontrada nesta competência.");
        var now = clock.UtcNow;
        if (evidence.Withdraw(routine, actorId, now))
        {
            Audit(client, routine, actorId, "fiscal_routine.evidence_withdrawn", evidence, now);
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private void Audit(Client client, FiscalRoutine routine, Guid actorId, string action,
        FiscalRoutineEvidence evidence, DateTimeOffset now) => db.AuditEvents.Add(new AuditEvent(
            client.OfficeId, actorId, client.Id, action, nameof(FiscalRoutine), routine.Id,
            new { period = routine.Period, evidenceId = evidence.Id, versionId = evidence.VersionId }, now));

    private IQueryable<FiscalRoutine> Find(Client client, DateOnly period) => db.Set<FiscalRoutine>()
        .Where(item => item.OfficeId == client.OfficeId && item.ClientId == client.Id && item.Period == period);

    private async Task<Client> AuthorizeAsync(Guid actorId, Guid clientId, bool write, CancellationToken ct)
    {
        var actor = await members.GetAsync(actorId, ct) ?? throw new DomainAuthorizationException("Membro indisponível.");
        var client = await clients.GetAsync(clientId, ct) ?? throw new DomainNotFoundException("Cliente não encontrado.");
        if (write) client.EnsureCanChange(actor); else client.EnsureCanView(actor);
        return client;
    }

    private Task LockAsync(Guid clientId, DateOnly period, CancellationToken ct)
    {
        var key = FormattableString.Invariant($"fiscal-routine:{clientId:D}:{period.DayNumber}");
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}

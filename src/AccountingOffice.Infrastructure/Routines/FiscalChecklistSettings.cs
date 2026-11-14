using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Routines;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalChecklistSettings(
    AccountingOfficeDbContext db,
    ITeamMemberRepository members,
    IOfficeRepository offices,
    IApplicationClock clock) : IFiscalChecklistSettings
{
    public async Task<FiscalChecklist> ReadAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await RequireAdminAsync(actorId, ct);
        var office = await GetOfficeAsync(actor.OfficeId, ct);
        return office.GetFiscalChecklist();
    }

    public async Task<FiscalChecklistRevisionHistory> ReadHistoryAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await RequireAdminAsync(actorId, ct);
        var office = await GetOfficeAsync(actor.OfficeId, ct);
        var revisions = await db.Set<FiscalChecklistRevision>().AsNoTracking()
            .Where(item => item.OfficeId == actor.OfficeId)
            .OrderByDescending(item => item.Revision).Take(20).ToArrayAsync(ct);
        var names = (await members.ListByOfficeAsync(actor.OfficeId, ct))
            .ToDictionary(member => member.Id, member => member.FullName);
        return new(OfficeTimeZoneResolver.Resolve(office.Timezone), revisions.Select(item =>
            new FiscalChecklistRevisionSnapshot(item.Id, item.Revision, item.GetChecklist(),
                names.GetValueOrDefault(item.RecordedById) ?? "Membro indisponível", item.RecordedAt)).ToArray());
    }

    public async Task UpdateAsync(Guid actorId, FiscalChecklist checklist, CancellationToken ct)
    {
        var actor = await RequireAdminAsync(actorId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var key = $"fiscal-checklist:{actor.OfficeId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);

        var office = await GetOfficeAsync(actor.OfficeId, ct);
        var now = clock.UtcNow;
        if (office.SetFiscalChecklist(checklist, now))
        {
            var number = (await db.Set<FiscalChecklistRevision>().Where(item => item.OfficeId == office.Id)
                .MaxAsync(item => (int?)item.Revision, ct) ?? 0) + 1;
            var revision = new FiscalChecklistRevision(actor, number, checklist, now);
            db.Set<FiscalChecklistRevision>().Add(revision);
            db.AuditEvents.Add(new AuditEvent(office.Id, actor.Id, null,
                "office.fiscal_checklist_updated", nameof(Office), office.Id,
                new { checklist, revisionId = revision.Id, revision = number }, now));
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private async Task<TeamMember> RequireAdminAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await members.GetAsync(actorId, ct);
        if (actor is null || !actor.IsActive || actor.Role != TeamRole.Admin)
            throw new DomainAuthorizationException("Somente administradores podem editar o modelo fiscal.");

        return actor;
    }

    private async Task<Office> GetOfficeAsync(Guid officeId, CancellationToken ct) =>
        await offices.GetAsync(officeId, ct) ?? throw new DomainNotFoundException("Escritório não encontrado.");
}


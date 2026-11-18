using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Offices;
using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Routines;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalTemplateCatalog(AccountingOfficeDbContext db, IApplicationClock clock)
    : IFiscalTemplateCatalog
{
    private const int PageSize = 20;

    public async Task<FiscalTemplateCatalogPage> ListAsync(Guid actorId, int page, CancellationToken ct)
    {
        var actor = await RequireAdminAsync(actorId, ct);
        var skip = Offset(page);
        var rows = await db.Set<FiscalTemplateRevision>().AsNoTracking()
            .Where(row => row.OfficeId == actor.OfficeId && !db.Set<FiscalTemplateRevision>()
                .Any(next => next.OfficeId == actor.OfficeId && next.TemplateId == row.TemplateId
                    && next.Revision > row.Revision))
            .OrderBy(row => row.Name).ThenBy(row => row.TemplateId)
            .Skip(skip).Take(PageSize + 1).ToArrayAsync(ct);
        var snapshots = await SnapshotsAsync(rows.Take(PageSize).ToArray(), ct);
        return new(page, rows.Length > PageSize, snapshots);
    }

    public async Task<FiscalTemplateHistory> GetAsync(Guid actorId, Guid templateId, int page, CancellationToken ct)
    {
        var actor = await RequireAdminAsync(actorId, ct);
        var skip = Offset(page);
        var latest = await LatestAsync(actor.OfficeId, templateId, ct)
            ?? throw new DomainNotFoundException("Modelo fiscal não encontrado.");
        var rows = await db.Set<FiscalTemplateRevision>().AsNoTracking()
            .Where(row => row.OfficeId == actor.OfficeId && row.TemplateId == templateId)
            .OrderByDescending(row => row.Revision).Skip(skip).Take(PageSize + 1).ToArrayAsync(ct);
        var zone = await db.Offices.Where(row => row.Id == actor.OfficeId)
            .Select(row => row.Timezone).SingleAsync(ct);
        var head = (await SnapshotsAsync([latest], ct))[0];
        return new(OfficeTimeZoneResolver.Resolve(zone), page, rows.Length > PageSize, head,
            await SnapshotsAsync(rows.Take(PageSize).ToArray(), ct));
    }

    public async Task<FiscalTemplateSnapshot> PreviewAsync(Guid actorId, FiscalTemplateDraft draft, CancellationToken ct)
    {
        var actor = await RequireAdminAsync(actorId, ct);
        var revision = await BuildAsync(actor, draft, ct);
        return Snapshot(revision, actor.FullName);
    }

    public async Task<Guid> PublishAsync(Guid actorId, FiscalTemplateDraft draft, CancellationToken ct)
    {
        // Revalidate after taking the transaction lock; preview never reserves a revision.
        var actor = await RequireAdminAsync(actorId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var key = $"fiscal-template:{actor.OfficeId:D}:{draft.TemplateId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        actor = await RequireAdminAsync(actorId, ct);
        var revision = await BuildAsync(actor, draft, ct);
        db.Set<FiscalTemplateRevision>().Add(revision);
        db.AuditEvents.Add(new AuditEvent(actor.OfficeId, actor.Id, null,
            "fiscal_template.published", nameof(FiscalTemplateRevision), revision.Id,
            new { revision.TemplateId, revision.Revision, revision.EffectiveFrom,
                revision.Name, revision.Service, revision.Profile, draft.Checklist }, revision.RecordedAt));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return revision.Id;
    }

    private async Task<FiscalTemplateRevision> BuildAsync(TeamMember actor, FiscalTemplateDraft draft, CancellationToken ct)
    {
        var previous = await LatestAsync(actor.OfficeId, draft.TemplateId, ct);
        if (draft.ExpectedRevision < 0 || draft.ExpectedRevision != (previous?.Revision ?? 0))
            throw new DomainConflictException("O modelo mudou. Reabra a revisão e confira uma nova prévia.");
        return new(actor, draft.TemplateId, previous, draft.Name, draft.Service, draft.Profile,
            draft.EffectiveFrom, draft.Checklist, clock.UtcNow);
    }

    private Task<FiscalTemplateRevision?> LatestAsync(Guid officeId, Guid templateId, CancellationToken ct) =>
        db.Set<FiscalTemplateRevision>().AsNoTracking()
            .Where(row => row.OfficeId == officeId && row.TemplateId == templateId)
            .OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);

    private async Task<TeamMember> RequireAdminAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(row => row.Id == actorId, ct);
        if (actor is null || !actor.IsActive || actor.Role != TeamRole.Admin)
            throw new DomainAuthorizationException("Somente administradores podem consultar e publicar modelos fiscais.");
        return actor;
    }

    private async Task<FiscalTemplateSnapshot[]> SnapshotsAsync(FiscalTemplateRevision[] rows, CancellationToken ct)
    {
        var ids = rows.Select(row => row.RecordedById).Distinct().ToArray();
        var names = await db.TeamMembers.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.FullName, ct);
        return rows.Select(row => Snapshot(row, names.GetValueOrDefault(row.RecordedById) ?? "Membro indisponível")).ToArray();
    }

    private static FiscalTemplateSnapshot Snapshot(FiscalTemplateRevision row, string author) =>
        new(row.Id, row.TemplateId, row.Revision, row.Name, row.Service, row.Profile,
            row.EffectiveFrom, row.GetChecklist(), author, row.RecordedAt);

    private static int Offset(int page)
    {
        if (page is < 1 or > 10000)
            throw new DomainValidationException("Informe uma página entre 1 e 10000.");
        return (page - 1) * PageSize;
    }
}

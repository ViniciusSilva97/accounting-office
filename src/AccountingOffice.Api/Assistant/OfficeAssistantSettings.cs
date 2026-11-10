using AccountingOffice.Application.Abstractions;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using AccountingOffice.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Api.Assistant;

public sealed record OfficeAssistantState(bool Enabled, bool CanManage);

public sealed class OfficeAssistantSettings(
    AccountingOfficeDbContext db,
    IOfficeRepository offices,
    IApplicationClock clock)
{
    public async Task<OfficeAssistantState> ReadAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await RequireMemberAsync(actorId, ct);
        var office = await db.Offices.AsNoTracking().SingleOrDefaultAsync(row => row.Id == actor.OfficeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        return new OfficeAssistantState(office.AssistantEnabled, actor.Role == TeamRole.Admin);
    }

    public async Task SetEnabledAsync(Guid actorId, bool enabled, CancellationToken ct)
    {
        var actor = await RequireMemberAsync(actorId, ct);
        if (actor.Role != TeamRole.Admin)
            throw new DomainAuthorizationException("Somente administradores podem configurar o assistente.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var lockKey = $"office-assistant:{actor.OfficeId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        var office = await GetOfficeAsync(actor.OfficeId, ct);
        var now = clock.UtcNow;
        if (office.SetAssistantEnabled(enabled, now))
        {
            db.AuditEvents.Add(new AuditEvent(office.Id, actor.Id, null,
                "office.assistant_setting_updated", nameof(Office), office.Id, new { enabled }, now));
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<TeamMember> RequireMemberAsync(Guid actorId, CancellationToken ct)
    {
        var actor = await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(member => member.Id == actorId, ct);
        if (actor is null || !actor.IsActive)
            throw new DomainAuthorizationException("Membro do escritório indisponível.");
        return actor;
    }

    private async Task<Office> GetOfficeAsync(Guid id, CancellationToken ct) =>
        await offices.GetAsync(id, ct) ?? throw new DomainNotFoundException("Escritório não encontrado.");
}

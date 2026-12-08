using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.Offices;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.Offices;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class OfficePortalRequestSettings(
    AccountingOfficeDbContext db,
    ITeamMemberRepository members,
    IOfficeRepository offices,
    IApplicationClock clock) : IOfficePortalRequestSettings
{
    public async Task<bool> ReadAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        var office = await LoadOfficeAsync(actor.OfficeId, cancellationToken);
        return office.PortalRequestOpeningEnabled;
    }

    public async Task SetOpeningAsync(Guid actorId, bool enabled, CancellationToken cancellationToken)
    {
        var actor = await RequireAdminAsync(actorId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM offices WHERE "Id" = {actor.OfficeId} FOR UPDATE
            """, cancellationToken);
        var office = await LoadOfficeAsync(actor.OfficeId, cancellationToken);
        if (office.PortalRequestOpeningEnabled != enabled)
        {
            var now = clock.UtcNow;
            var previous = office.PortalRequestOpeningEnabled;
            office.SetPortalRequestOpening(enabled, now);
            db.AuditEvents.Add(new AuditEvent(office.Id, actor.Id, null, "office.portal_requests.settings_updated",
                "Office", office.Id, new { previous, enabled }, now));
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<TeamMember> RequireAdminAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(actorId, cancellationToken);
        if (actor is not { IsActive: true, Role: TeamRole.Admin })
        {
            throw new DomainAuthorizationException("Somente administradores podem configurar as solicitações pelo portal.");
        }

        return actor;
    }

    private async Task<Office> LoadOfficeAsync(Guid officeId, CancellationToken cancellationToken) =>
        await offices.GetAsync(officeId, cancellationToken)
        ?? throw new DomainNotFoundException("Escritório não encontrado.");
}

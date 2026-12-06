using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class AdmissionReviewService(
    AccountingOfficeDbContext db,
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IApplicationClock clock) : IAdmissionReviewService
{
    public async Task SetAsync(AdmissionReviewCommand command, CancellationToken cancellationToken)
    {
        var actor = await members.GetAsync(command.ActorId, cancellationToken)
            ?? throw new DomainNotFoundException("Usuário responsável pela ação não encontrado.");
        var client = await clients.GetAsync(command.ClientId, cancellationToken)
            ?? throw new DomainNotFoundException("Cliente não encontrado.");
        client.EnsureCanChange(actor);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Serialize edits to different items and read the request status after waiting for any writer.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM service_requests
            WHERE "Id" = {command.RequestId} AND "ClientId" = {client.Id} AND "OfficeId" = {client.OfficeId}
            FOR UPDATE
            """, cancellationToken);
        var request = await db.ServiceRequests.SingleOrDefaultAsync(
            item => item.Id == command.RequestId && item.ClientId == client.Id && item.OfficeId == client.OfficeId,
            cancellationToken) ?? throw new DomainNotFoundException("Solicitação não encontrada.");

        var activity = request.SetAdmissionReview(actor, command.Item, command.Reviewed, clock.UtcNow);
        if (activity is not null)
        {
            requests.AddActivity(activity);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}

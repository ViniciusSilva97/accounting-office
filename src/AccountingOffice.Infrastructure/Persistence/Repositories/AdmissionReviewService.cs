using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;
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
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);

        var activity = request.SetAdmissionReview(actor, command.Item, command.Reviewed, clock.UtcNow);
        if (activity is not null)
        {
            requests.AddActivity(activity);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}

internal static class AdmissionRequestLock
{
    public static async Task<ServiceRequest> AcquireAsync(
        AccountingOfficeDbContext db, Guid requestId, Guid clientId, Guid officeId, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT 1 FROM service_requests
            WHERE "Id" = {requestId} AND "ClientId" = {clientId} AND "OfficeId" = {officeId}
            FOR UPDATE
            """, cancellationToken);
        return await db.ServiceRequests.SingleOrDefaultAsync(
            item => item.Id == requestId && item.ClientId == clientId && item.OfficeId == officeId,
            cancellationToken) ?? throw new DomainNotFoundException("Solicitação não encontrada.");
    }
}

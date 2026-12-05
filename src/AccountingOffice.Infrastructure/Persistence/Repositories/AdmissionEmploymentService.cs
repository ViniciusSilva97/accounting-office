using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Identity;
using AccountingOffice.Domain.ServiceRequests;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Persistence.Repositories;

internal sealed class AdmissionEmploymentService(
    AccountingOfficeDbContext db,
    IClientRepository clients,
    ITeamMemberRepository members,
    IServiceRequestRepository requests,
    IApplicationClock clock) : IAdmissionEmploymentService
{
    public async Task<AdmissionEmploymentWorkspace> ReadAsync(
        Guid actorId, Guid clientId, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanView(actor);
        var workers = await db.Set<PayrollWorker>().AsNoTracking()
            .Where(worker => worker.ClientId == client.Id)
            .OrderBy(worker => worker.Name).ThenBy(worker => worker.Id)
            .Select(worker => new PayrollWorkerOption(worker.Id, worker.Name)).ToArrayAsync(cancellationToken);
        var employments = await (
            from employment in db.Set<PayrollEmployment>().AsNoTracking()
            join worker in db.Set<PayrollWorker>().AsNoTracking()
                on new { employment.ClientId, Id = employment.WorkerId } equals new { worker.ClientId, worker.Id }
            where employment.ClientId == client.Id
            select new PayrollEmploymentSnapshot(employment.RequestId, worker.Name, employment.ExternalStatus,
                employment.ExternalVersion, employment.ExternalReference))
            .ToDictionaryAsync(employment => employment.RequestId, cancellationToken);
        return new AdmissionEmploymentWorkspace(workers, employments);
    }

    public async Task<bool> RegisterAsync(AdmissionEmploymentCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        if (await db.Set<PayrollEmployment>().AnyAsync(
                employment => employment.RequestId == request.Id, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        if (request.AdmissionWorkerName is not { } name || request.AdmissionJobTitle is not { } jobTitle
            || request.AdmissionExpectedStartDate is not { } expectedStartDate)
        {
            throw new DomainValidationException("O vínculo exige um pedido de admissão com os dados informados.");
        }

        var activity = request.RecordPlannedEmployment(actor, clock.UtcNow);
        PayrollWorker worker;
        if (command.WorkerId is { } workerId)
        {
            worker = await db.Set<PayrollWorker>().SingleOrDefaultAsync(
                item => item.ClientId == client.Id && item.Id == workerId, cancellationToken)
                ?? throw new DomainNotFoundException("Selecione um trabalhador cadastrado neste cliente.");
        }
        else
        {
            worker = new PayrollWorker(client.Id, name);
            db.Set<PayrollWorker>().Add(worker);
        }

        db.Set<PayrollEmployment>().Add(new PayrollEmployment(request.Id, client.Id, worker.Id, jobTitle, expectedStartDate));
        requests.AddActivity(activity);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task RecordExternalAsync(AdmissionExternalCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        var employment = await db.Set<PayrollEmployment>().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.RequestId == request.Id, cancellationToken)
            ?? throw new DomainNotFoundException("Registre o vínculo previsto antes de acompanhar o processamento externo.");
        var activity = request.RecordExternalAdmission(actor, employment, command.ExpectedVersion,
            command.Status, command.Reference, clock.UtcNow);
        requests.AddActivity(activity);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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
}

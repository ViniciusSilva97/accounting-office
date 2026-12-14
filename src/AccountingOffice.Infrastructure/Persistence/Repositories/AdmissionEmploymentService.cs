using AccountingOffice.Application.Abstractions;
using AccountingOffice.Application.ServiceRequests;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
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
        var visibleVersions =
            from version in db.Set<ClientDocumentVersion>().AsNoTracking()
            join document in db.ClientDocuments.AsNoTracking() on version.DocumentId equals document.Id
            where document.ClientId == client.Id && document.OfficeId == client.OfficeId
            select new { version.Id, version.DocumentId, version.Number, document.DeliveredVersionId };
        var employments = await (
            from employment in db.Set<PayrollEmployment>().AsNoTracking()
            join request in db.ServiceRequests.AsNoTracking() on employment.RequestId equals request.Id
            join worker in db.Set<PayrollWorker>().AsNoTracking()
                on new { employment.ClientId, Id = employment.WorkerId } equals new { worker.ClientId, worker.Id }
            join version in visibleVersions
                on employment.ReceiptVersionId equals (Guid?)version.Id into receiptVersions
            from receipt in receiptVersions.DefaultIfEmpty()
            where employment.ClientId == client.Id && request.ClientId == client.Id && request.OfficeId == client.OfficeId
            select new PayrollEmploymentSnapshot(employment.RequestId, worker.Name, employment.ExternalStatus,
                employment.ExternalVersion, employment.ExternalReference, (Guid?)receipt.DocumentId,
                (Guid?)receipt.Id, (int?)receipt.Number, employment.WorkerId, employment.JobTitle,
                employment.ExpectedStartDate)
            {
                RequestStatus = request.Status,
                TerminationDate = employment.TerminationDate,
                TerminationRecordedAt = employment.TerminationRecordedAt,
                TerminationReference = employment.TerminationReference,
                ReceiptDeliveredInPortal = receipt.DeliveredVersionId != null
                    && receipt.DeliveredVersionId == (Guid?)receipt.Id,
                ReceiptDeliveredOutsidePortal = db.ServiceRequestActivities.Any(activity =>
                    activity.RequestId == request.Id && activity.Type == ServiceRequestActivityType.ReceiptHandedOff
                    && activity.RelatedDocumentVersionId != null && activity.RelatedDocumentVersionId == (Guid?)receipt.Id),
            })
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

    public async Task RecordReceiptAsync(AdmissionReceiptCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        var employment = await db.Set<PayrollEmployment>().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.RequestId == request.Id, cancellationToken)
            ?? throw new DomainNotFoundException("Registre o vínculo previsto antes de indicar o comprovante.");
        var version = await LoadLinkedReceiptVersionAsync(client, request.Id, command.VersionId, cancellationToken);

        var activity = request.RecordAdmissionReceipt(actor, employment, version, command.ExpectedVersionId, clock.UtcNow);
        if (activity is not null)
        {
            requests.AddActivity(activity);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> RecordReceiptDeliveryAsync(
        AdmissionReceiptDeliveryCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        var employment = await db.Set<PayrollEmployment>().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.RequestId == request.Id, cancellationToken)
            ?? throw new DomainNotFoundException("Registre o vínculo previsto antes de registrar a entrega.");
        var version = await LoadLinkedReceiptVersionAsync(client, request.Id, command.VersionId, cancellationToken);

        await db.Entry(request).Collection(item => item.Activities).Query()
            .Where(item => item.Type == ServiceRequestActivityType.ReceiptHandedOff
                && item.RelatedDocumentVersionId == version.Id)
            .LoadAsync(cancellationToken);
        var activity = request.RecordAdmissionReceiptDelivery(actor, employment, version, command.Delivery, clock.UtcNow);
        if (activity is not null)
        {
            requests.AddActivity(activity);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return activity is not null;
    }

    public async Task<IReadOnlyList<PayrollJobChangeSnapshot>> ListJobChangesAsync(
        Guid actorId, Guid clientId, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanView(actor);
        return await db.Set<PayrollJobChange>().AsNoTracking()
            .Where(change => change.ClientId == client.Id)
            .OrderByDescending(change => change.EffectiveDate)
            .ThenByDescending(change => change.Revision)
            .Select(change => new PayrollJobChangeSnapshot(change.EmploymentRequestId, change.EffectiveDate, change.Revision,
                change.JobTitle, change.CancelledAt, change.CancellationReason)
            {
                ConfirmedAt = change.ConfirmedAt,
                ConfirmationReference = change.ConfirmationReference,
            })
            .ToArrayAsync(cancellationToken);
    }

    public async Task<bool> PlanJobChangeAsync(PlanPayrollJobChangeCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        var employment = await db.Set<PayrollEmployment>().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.RequestId == request.Id, cancellationToken)
            ?? throw new DomainNotFoundException("Vínculo previsto não encontrado.");
        var existing = await db.Set<PayrollJobChange>().AsNoTracking()
            .Where(change => change.ClientId == client.Id && change.EmploymentRequestId == request.Id
                && change.EffectiveDate == command.EffectiveDate)
            .OrderByDescending(change => change.Revision).FirstOrDefaultAsync(cancellationToken);
        employment.EnsureEventWithinEmployment(command.EffectiveDate);
        var planned = PayrollJobChange.Plan(employment, command.JobTitle, command.EffectiveDate,
            (existing?.Revision ?? 0) + 1, actor.Id, clock.UtcNow);
        if (existing is { CancelledAt: null })
        {
            if (existing.JobTitle != planned.JobTitle)
            {
                throw new DomainConflictException("Já existe uma alteração de cargo para este vínculo na data informada.");
            }

            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        db.Set<PayrollJobChange>().Add(planned);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> ConfirmJobChangeAsync(ConfirmPayrollJobChangeCommand command, CancellationToken cancellationToken) =>
        UpdateJobChangeAsync(command.ActorId, command.ClientId, command.RequestId, command.EffectiveDate, command.Revision,
            (change, actorId, now) => change.Confirm(command.Reference, actorId, now), cancellationToken);

    public Task<bool> CancelJobChangeAsync(CancelPayrollJobChangeCommand command, CancellationToken cancellationToken) =>
        UpdateJobChangeAsync(command.ActorId, command.ClientId, command.RequestId, command.EffectiveDate, command.Revision,
            (change, actorId, now) => change.Cancel(command.Reason, actorId, now), cancellationToken);

    private async Task<bool> UpdateJobChangeAsync(
        Guid actorId, Guid clientId, Guid requestId, DateOnly effectiveDate, int revision,
        Func<PayrollJobChange, Guid, DateTimeOffset, bool> update, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, requestId, client.Id, client.OfficeId,
            cancellationToken);
        var change = await db.Set<PayrollJobChange>().SingleOrDefaultAsync(
            item => item.ClientId == client.Id && item.EmploymentRequestId == request.Id
                && item.EffectiveDate == effectiveDate && item.Revision == revision, cancellationToken)
            ?? throw new DomainNotFoundException("Previsão de alteração de cargo não encontrada.");
        var updated = update(change, actor.Id, clock.UtcNow);
        if (updated)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return updated;
    }

    public async Task<IReadOnlyList<PayrollVacationSnapshot>> ListVacationsAsync(
        Guid actorId, Guid clientId, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanView(actor);
        return await db.Set<PayrollVacation>().AsNoTracking()
            .Where(vacation => vacation.ClientId == client.Id)
            .OrderByDescending(vacation => vacation.StartDate)
            .ThenByDescending(vacation => vacation.RecordedAt)
            .ThenBy(vacation => vacation.Id)
            .Select(vacation => new PayrollVacationSnapshot(vacation.Id, vacation.EmploymentRequestId,
                vacation.StartDate, vacation.EndDate, vacation.CancelledAt, vacation.CancellationReason)
            {
                ConfirmedAt = vacation.ConfirmedAt,
                ConfirmationReference = vacation.ConfirmationReference,
            })
            .ToArrayAsync(cancellationToken);
    }

    public async Task<bool> PlanVacationAsync(PlanPayrollVacationCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        var employment = await db.Set<PayrollEmployment>().AsNoTracking().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.RequestId == request.Id, cancellationToken)
            ?? throw new DomainNotFoundException("Vínculo previsto não encontrado.");
        employment.EnsureEventWithinEmployment(command.EndDate);
        var planned = PayrollVacation.Plan(employment, command.StartDate, command.EndDate, actor.Id, clock.UtcNow);
        var overlap = await db.Set<PayrollVacation>().AsNoTracking().FirstOrDefaultAsync(
            vacation => vacation.ClientId == client.Id && vacation.EmploymentRequestId == request.Id
                && vacation.CancelledAt == null && vacation.StartDate <= planned.EndDate
                && vacation.EndDate >= planned.StartDate, cancellationToken);
        if (overlap is not null)
        {
            if (overlap.StartDate != planned.StartDate || overlap.EndDate != planned.EndDate)
            {
                throw new DomainConflictException("O período coincide com outro planejamento de férias deste vínculo.");
            }

            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        db.Set<PayrollVacation>().Add(planned);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> ConfirmVacationAsync(ConfirmPayrollVacationCommand command, CancellationToken cancellationToken) =>
        UpdateVacationAsync(command.ActorId, command.ClientId, command.RequestId, command.VacationId,
            (vacation, actorId, now) => vacation.Confirm(command.Reference, actorId, now), cancellationToken);

    public Task<bool> CancelVacationAsync(CancelPayrollVacationCommand command, CancellationToken cancellationToken) =>
        UpdateVacationAsync(command.ActorId, command.ClientId, command.RequestId, command.VacationId,
            (vacation, actorId, now) => vacation.Cancel(command.Reason, actorId, now), cancellationToken);

    private async Task<bool> UpdateVacationAsync(
        Guid actorId, Guid clientId, Guid requestId, Guid vacationId,
        Func<PayrollVacation, Guid, DateTimeOffset, bool> update, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, requestId, client.Id, client.OfficeId, cancellationToken);
        var vacation = await db.Set<PayrollVacation>().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.EmploymentRequestId == request.Id && row.Id == vacationId,
            cancellationToken) ?? throw new DomainNotFoundException("Planejamento de férias não encontrado.");
        var updated = update(vacation, actor.Id, clock.UtcNow);
        if (updated)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return updated;
    }

    public async Task<IReadOnlyList<PayrollAbsenceSnapshot>> ListAbsencesAsync(
        Guid actorId, Guid clientId, Guid requestId, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(actorId, clientId, cancellationToken);
        client.EnsureCanView(actor);
        return await db.Set<PayrollAbsence>().AsNoTracking()
            .Where(absence => absence.ClientId == client.Id && absence.EmploymentRequestId == requestId)
            .OrderByDescending(absence => absence.StartDate)
            .Select(absence => new PayrollAbsenceSnapshot(absence.Id, absence.StartDate, absence.LastDay))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<bool> StartAbsenceAsync(StartPayrollAbsenceCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        var employment = await db.Set<PayrollEmployment>().AsNoTracking().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.RequestId == request.Id, cancellationToken)
            ?? throw new DomainNotFoundException("Vínculo previsto não encontrado.");
        var newAbsence = PayrollAbsence.Start(employment, command.StartDate, actor.Id, clock.UtcNow);
        var absences = db.Set<PayrollAbsence>().Where(row => row.ClientId == client.Id && row.EmploymentRequestId == request.Id);
        if (await absences.AnyAsync(row => row.StartDate == command.StartDate, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        if (employment.TerminationDate is not null)
            throw new DomainConflictException("O vínculo desligado não aceita a abertura de um afastamento.");

        if (await absences.AnyAsync(row => row.LastDay == null || row.LastDay >= command.StartDate, cancellationToken))
        {
            throw new DomainConflictException("Já existe um afastamento em aberto ou um período que coincide com essa data.");
        }

        db.Set<PayrollAbsence>().Add(newAbsence);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> CloseAbsenceAsync(ClosePayrollAbsenceCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId,
            cancellationToken);
        var absence = await db.Set<PayrollAbsence>().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.EmploymentRequestId == request.Id && row.Id == command.AbsenceId,
            cancellationToken) ?? throw new DomainNotFoundException("Afastamento não encontrado neste vínculo.");
        var closed = absence.Close(command.LastDay, actor.Id, clock.UtcNow);
        if (closed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return closed;
    }

    public async Task<bool> RecordTerminationAsync(RecordPayrollTerminationCommand command, CancellationToken cancellationToken)
    {
        var (actor, client) = await LoadAccessAsync(command.ActorId, command.ClientId, cancellationToken);
        client.EnsureCanChange(actor);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await AdmissionRequestLock.AcquireAsync(db, command.RequestId, client.Id, client.OfficeId, cancellationToken);
        var employment = await db.Set<PayrollEmployment>().SingleOrDefaultAsync(
            row => row.ClientId == client.Id && row.RequestId == request.Id, cancellationToken)
            ?? throw new DomainNotFoundException("Vínculo previsto não encontrado.");

        if (!employment.RecordTermination(command.LastDay, command.Reference, actor.Id, clock.UtcNow))
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        if (await db.Set<PayrollAbsence>().AnyAsync(row => row.ClientId == client.Id && row.EmploymentRequestId == request.Id
            && (row.LastDay == null || row.LastDay > command.LastDay), cancellationToken))
            throw new DomainConflictException("Confira os afastamentos em aberto ou posteriores ao último dia do vínculo.");
        if (await db.Set<PayrollVacation>().AnyAsync(row => row.ClientId == client.Id && row.EmploymentRequestId == request.Id
            && row.CancelledAt == null && row.EndDate > command.LastDay, cancellationToken))
            throw new DomainConflictException("Confira as férias que ultrapassam o último dia do vínculo.");
        if (await db.Set<PayrollJobChange>().AnyAsync(row => row.ClientId == client.Id && row.EmploymentRequestId == request.Id
            && row.CancelledAt == null && row.EffectiveDate > command.LastDay, cancellationToken))
            throw new DomainConflictException("Confira as alterações de cargo posteriores ao último dia do vínculo.");

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<ClientDocumentVersion> LoadLinkedReceiptVersionAsync(
        Client client, Guid requestId, Guid versionId, CancellationToken cancellationToken)
    {
        return await (
            from item in db.Set<ClientDocumentVersion>().AsNoTracking()
            join document in db.ClientDocuments.AsNoTracking() on item.DocumentId equals document.Id
            where item.Id == versionId && document.ClientId == client.Id && document.OfficeId == client.OfficeId
                && db.ServiceRequestDocumentLinks.Any(link => link.RequestId == requestId
                    && link.DocumentId == item.DocumentId && link.UnlinkedAt == null)
            select item).SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainValidationException("Selecione uma versão de documento vinculado a esta solicitação.");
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

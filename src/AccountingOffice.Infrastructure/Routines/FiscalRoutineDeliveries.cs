using AccountingOffice.Application.Routines;
using AccountingOffice.Domain.Audit;
using AccountingOffice.Domain.Clients;
using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.Documents;
using AccountingOffice.Domain.Routines;
using Microsoft.EntityFrameworkCore;

namespace AccountingOffice.Infrastructure.Routines;

public sealed partial class FiscalRoutineService
{
    public async Task RecordDeliveryAsync(RecordFiscalDeliveryCommand command, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(command.ClientId, command.Period, ct);
        var client = await AuthorizeAsync(command.ActorId, command.ClientId, write: true, ct);
        var routine = await Find(client, command.Period).AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException("Inicie a rotina desta competência.");
        var office = await offices.GetAsync(client.OfficeId, ct)
            ?? throw new DomainNotFoundException("Escritório não encontrado.");
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(office.Timezone)).DateTime);
        var delivery = FiscalDelivery.Record(routine, command.VersionId, command.Recipient, command.DeliveredOn,
            command.Channel, command.Reference, command.ActorId, today, now);
        var prior = await db.Set<FiscalDelivery>().AsNoTracking().SingleOrDefaultAsync(
            x => x.RoutineId == routine.Id && x.VersionId == command.VersionId, ct);
        if (prior is not null)
        {
            if (!prior.HasSameDetails(delivery))
                throw new DomainConflictException("Esta versão já tem uma entrega fiscal registrada com outros dados.");

            await transaction.CommitAsync(ct);
            return;
        }

        var option = await DeliveryOptions(client, routine.Period, versionId: command.VersionId)
            .SingleOrDefaultAsync(ct)
            ?? throw new DomainValidationException("Selecione uma versão analisada de um documento fiscal desta competência e cliente.");
        db.Set<FiscalDelivery>().Add(delivery);
        db.AuditEvents.Add(new AuditEvent(client.OfficeId, command.ActorId, client.Id,
            "fiscal_routine.delivery_recorded", nameof(FiscalRoutine), routine.Id,
            new { period = routine.Period, deliveryId = delivery.Id, versionId = option.VersionId,
                title = option.Title, version = option.VersionNumber, delivery.DeliveredOn }, now));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private IQueryable<FiscalDeliveryOption> DeliveryOptions(
        Client client, DateOnly period, Guid? versionId = null, Guid? excludeRoutineId = null) =>
        from document in db.ClientDocuments.AsNoTracking()
        join version in db.Set<ClientDocumentVersion>().AsNoTracking() on document.Id equals version.DocumentId
        where document.OfficeId == client.OfficeId && document.ClientId == client.Id
            && document.Category == ClientDocumentCategory.Fiscal && document.Competence == period
            && (versionId == null || version.Id == versionId)
            && (excludeRoutineId == null || !db.Set<FiscalDelivery>().Any(delivery =>
                delivery.RoutineId == excludeRoutineId && delivery.VersionId == version.Id))
            && (version.Id == document.DeliveredVersionId
                || (document.Status == ClientDocumentStatus.ReadyForDelivery
                    && !db.Set<ClientDocumentVersion>().Any(other => other.DocumentId == document.Id && other.Number > version.Number)))
        orderby document.Title, version.Id
        select new FiscalDeliveryOption(document.Id, version.Id, version.Number, document.Title);

    private async Task<FiscalDeliveryOverview> ReadDeliveriesAsync(Client client, FiscalRoutine routine,
        IReadOnlyDictionary<Guid, string> names, CancellationToken ct)
    {
        var entries = await (from delivery in db.Set<FiscalDelivery>().AsNoTracking()
            join version in db.Set<ClientDocumentVersion>().AsNoTracking() on delivery.VersionId equals version.Id
            join document in db.ClientDocuments.AsNoTracking() on version.DocumentId equals document.Id
            where delivery.RoutineId == routine.Id && document.OfficeId == client.OfficeId && document.ClientId == client.Id
            orderby delivery.DeliveredOn descending, delivery.RecordedAt descending, delivery.Id
            select new { Delivery = delivery, Document = new FiscalDeliveryOption(document.Id, version.Id, version.Number, document.Title) })
            .ToArrayAsync(ct);
        var options = await DeliveryOptions(client, routine.Period, excludeRoutineId: routine.Id).ToArrayAsync(ct);
        return new(options, entries.Select(entry => new FiscalDeliverySnapshot(entry.Delivery,
            entry.Document, names.GetValueOrDefault(entry.Delivery.RecordedById) ?? "Membro indisponível")).ToArray());
    }
}

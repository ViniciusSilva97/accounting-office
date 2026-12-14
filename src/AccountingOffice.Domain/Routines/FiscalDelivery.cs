using AccountingOffice.Domain.Common;
using AccountingOffice.Domain.ServiceRequests;

namespace AccountingOffice.Domain.Routines;

public sealed class FiscalDelivery : Entity
{
    private FiscalDelivery() { }

    public Guid RoutineId { get; private set; }
    public Guid VersionId { get; private set; }
    public string Recipient { get; private set; } = string.Empty;
    public DateOnly DeliveredOn { get; private set; }
    public OfficeIntakeChannel Channel { get; private set; }
    public string? Reference { get; private set; }
    public Guid RecordedById { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    public static FiscalDelivery Record(FiscalRoutine routine, Guid versionId, string? recipient, DateOnly deliveredOn,
        OfficeIntakeChannel channel, string? reference, Guid actorId, DateOnly today, DateTimeOffset now)
    {
        if (routine.ExternalProcessedAt is null)
            throw new DomainValidationException("Registre a apuração externa antes de registrar a entrega fiscal.");
        if (versionId == Guid.Empty || actorId == Guid.Empty)
            throw new DomainValidationException("Selecione a versão do documento e confira o responsável.");

        var name = recipient?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 180)
            throw new DomainValidationException("Informe o destinatário com até 180 caracteres.");
        if (deliveredOn == default || deliveredOn > today)
            throw new DomainValidationException("Informe uma data de entrega válida.");
        if (channel is not (OfficeIntakeChannel.InPerson or OfficeIntakeChannel.Message or OfficeIntakeChannel.Email))
            throw new DomainValidationException("Informe se a entrega foi presencial, por mensagem ou por e-mail.");

        var normalized = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (normalized?.Length > 500)
            throw new DomainValidationException("Informe uma referência de entrega com até 500 caracteres.");

        return new FiscalDelivery
        {
            RoutineId = routine.Id,
            VersionId = versionId,
            Recipient = name,
            DeliveredOn = deliveredOn,
            Channel = channel,
            Reference = normalized,
            RecordedById = actorId,
            RecordedAt = now,
        };
    }

    public bool HasSameDetails(FiscalDelivery candidate) =>
        Recipient == candidate.Recipient && DeliveredOn == candidate.DeliveredOn
        && Channel == candidate.Channel && Reference == candidate.Reference;
}

using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.ServiceRequests;

public sealed class PayrollEmployment
{
    public PayrollEmployment(Guid requestId, Guid clientId, Guid workerId, string jobTitle, DateOnly expectedStartDate)
    {
        RequestId = requestId;
        ClientId = clientId;
        WorkerId = workerId;
        JobTitle = jobTitle;
        ExpectedStartDate = expectedStartDate;
    }

    public Guid RequestId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid WorkerId { get; private set; }
    public string JobTitle { get; private set; }
    public DateOnly ExpectedStartDate { get; private set; }
    public ExternalAdmissionStatus ExternalStatus { get; private set; }
    public int ExternalVersion { get; private set; }
    public string? ExternalReference { get; private set; }
    public Guid? ReceiptVersionId { get; private set; }
    public DateOnly? TerminationDate { get; private set; }
    public Guid? TerminationRecordedById { get; private set; }
    public DateTimeOffset? TerminationRecordedAt { get; private set; }
    public string? TerminationReference { get; private set; }

    public bool RecordTermination(DateOnly lastDay, string? reference, Guid actorId, DateTimeOffset now)
    {
        if (ExternalStatus != ExternalAdmissionStatus.Accepted)
            throw new DomainConflictException("O vínculo precisa ter retorno aceito antes de registrar o desligamento.");
        if (lastDay < ExpectedStartDate)
            throw new DomainValidationException("Informe um último dia igual ou posterior ao início do vínculo.");

        var normalized = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (normalized?.Length > 120)
            throw new DomainValidationException("Informe uma referência com até 120 caracteres.");

        if (TerminationDate is { } recordedDate)
        {
            if (recordedDate != lastDay || TerminationReference != normalized)
                throw new DomainConflictException("O desligamento já foi registrado com outros dados.");
            return false;
        }

        TerminationDate = lastDay;
        TerminationRecordedById = actorId;
        TerminationRecordedAt = now;
        TerminationReference = normalized;
        return true;
    }

    public void EnsureEventWithinEmployment(DateOnly date)
    {
        if (TerminationDate is { } end && date > end)
            throw new DomainConflictException("O evento ultrapassa o último dia do vínculo.");
    }

    internal bool SetReceipt(Guid? expectedVersionId, Guid versionId)
    {
        if (ExternalStatus != ExternalAdmissionStatus.Accepted)
        {
            throw new DomainConflictException("Registre um retorno aceito antes de indicar o comprovante.");
        }

        if (ReceiptVersionId == versionId)
        {
            return false;
        }

        if (ReceiptVersionId != expectedVersionId)
        {
            throw new DomainConflictException("O comprovante mudou. Confira a versão atual antes de continuar.");
        }

        ReceiptVersionId = versionId;
        return true;
    }

    internal string RecordExternalStatus(int expectedVersion, ExternalAdmissionStatus next, string? reference)
    {
        if (ExternalVersion != expectedVersion)
        {
            throw new DomainConflictException("O processamento externo mudou. Confira o estado atual antes de registrar.");
        }

        var transitionAllowed = (ExternalStatus, next) switch
        {
            (ExternalAdmissionStatus.AwaitingSend or ExternalAdmissionStatus.Rejected, ExternalAdmissionStatus.Sent) => true,
            (ExternalAdmissionStatus.Sent, ExternalAdmissionStatus.Accepted or ExternalAdmissionStatus.Rejected) => true,
            _ => false,
        };
        if (!transitionAllowed)
        {
            throw new DomainConflictException("A ação não está disponível no estado atual do processamento externo.");
        }

        var value = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (value?.Length > 120)
        {
            throw new DomainValidationException("A referência externa deve ter no máximo 120 caracteres.");
        }

        ExternalStatus = next;
        ExternalVersion++;
        if (next == ExternalAdmissionStatus.Sent || value is not null)
        {
            ExternalReference = value;
        }

        var label = next switch
        {
            ExternalAdmissionStatus.Sent => "Envio registrado",
            ExternalAdmissionStatus.Accepted => "Retorno aceito",
            ExternalAdmissionStatus.Rejected => "Retorno rejeitado",
            _ => throw new InvalidOperationException(),
        };
        return value is null ? label : $"{label} — {value}";
    }
}

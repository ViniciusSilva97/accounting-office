using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Accounting;

public sealed class AccountingMonthEvidence
{
    private AccountingMonthEvidence() { }

    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public Guid Id { get; private set; }
    public Guid VersionId { get; private set; }
    public string DocumentTitle { get; private set; } = string.Empty;
    public Guid LinkedById { get; private set; }
    public DateTimeOffset LinkedAt { get; private set; }
    public Guid? RemovedById { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }

    public static AccountingMonthEvidence Link(AccountingMonth month, Guid id, Guid versionId, string title,
        Guid actorId, DateTimeOffset now)
    {
        month.EnsureOpen();
        if (id == Guid.Empty || versionId == Guid.Empty)
            throw new DomainValidationException("Selecione a versão do comprovante.");

        return new AccountingMonthEvidence
        {
            ClientId = month.ClientId,
            Period = month.Period,
            Id = id,
            VersionId = versionId,
            DocumentTitle = title,
            LinkedById = actorId,
            LinkedAt = now,
        };
    }

    public void Remove(AccountingMonth month, Guid actorId, DateTimeOffset now)
    {
        if (RemovedAt is not null)
            return;

        month.EnsureOpen();
        RemovedById = actorId;
        RemovedAt = now;
    }
}

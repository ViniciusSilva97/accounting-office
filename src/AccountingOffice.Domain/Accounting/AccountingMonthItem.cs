using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Accounting;

public sealed class AccountingMonthItem : Entity
{
    private AccountingMonthItem() { }

    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public Guid OpenedById { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public Guid? ResolvedById { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public static AccountingMonthItem Open(AccountingMonth month, string? title, Guid actorId, DateTimeOffset now)
    {
        month.EnsureOpen();
        var normalized = title?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 180)
            throw new DomainValidationException("Informe uma pendência com até 180 caracteres.");

        return new AccountingMonthItem
        {
            ClientId = month.ClientId,
            Period = month.Period,
            Title = normalized,
            OpenedById = actorId,
            OpenedAt = now,
        };
    }

    public void Resolve(Guid actorId, DateTimeOffset now)
    {
        if (ResolvedAt is not null)
            return;

        ResolvedById = actorId;
        ResolvedAt = now;
    }
}

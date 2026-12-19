using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Accounting;

[Flags]
public enum AccountingChecklist
{
    None = 0,
    Documents = 1,
    Bank = 2,
    Balances = 4,
    All = Documents | Bank | Balances,
}

public sealed class AccountingMonth
{
    private AccountingMonth() { }

    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public Guid OpenedById { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public AccountingChecklist Checklist { get; private set; }
    public Guid? ReviewedById { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    public void SetChecklistItem(AccountingChecklist item, bool completed)
    {
        EnsureOpen();
        if (item is not (AccountingChecklist.Documents or AccountingChecklist.Bank or AccountingChecklist.Balances))
            throw new DomainValidationException("Selecione um item válido do checklist.");

        Checklist = completed ? Checklist | item : Checklist & ~item;
    }

    public void EnsureOpen()
    {
        if (ReviewedAt is not null)
            throw new DomainConflictException("A competência já foi revisada e está disponível para consulta.");
    }

    public void Review(bool hasOpenItems, Guid actorId, DateTimeOffset now)
    {
        if (ReviewedAt is not null)
            return;
        if (Checklist != AccountingChecklist.All || hasOpenItems)
            throw new DomainValidationException("Conclua o checklist e resolva as pendências antes de registrar a revisão.");

        ReviewedById = actorId;
        ReviewedAt = now;
    }
}

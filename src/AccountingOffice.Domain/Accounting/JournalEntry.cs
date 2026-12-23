using AccountingOffice.Domain.Common;

namespace AccountingOffice.Domain.Accounting;

public sealed class JournalEntry
{
    public const decimal MaxAmount = 999_999_999_999.99m;

    private JournalEntry() { }

    public Guid ClientId { get; private set; }
    public DateOnly Period { get; private set; }
    public Guid Id { get; private set; }
    public DateOnly EntryDate { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public string DebitCode { get; private set; } = string.Empty;
    public string CreditCode { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public Guid? ReversesId { get; private set; }
    public Guid? EvidenceId { get; private set; }
    public Guid CreatedById { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static JournalEntry Create(AccountingMonth month, Guid id, DateOnly entryDate, string? description,
        string? debitCode, string? creditCode, decimal amount, Guid? evidenceId, Guid actorId, DateTimeOffset now)
    {
        if (id == Guid.Empty)
            throw new DomainValidationException("Atualize a página para registrar o lançamento.");
        if (entryDate.Year != month.Period.Year || entryDate.Month != month.Period.Month)
            throw new DomainValidationException("A data do lançamento deve pertencer à competência selecionada.");

        var history = description?.Trim();
        if (string.IsNullOrEmpty(history) || history.Length > 240)
            throw new DomainValidationException("Informe um histórico com até 240 caracteres.");

        var debit = LedgerAccount.NormalizeCode(debitCode);
        var credit = LedgerAccount.NormalizeCode(creditCode);
        if (debit == credit)
            throw new DomainValidationException("Selecione contas diferentes para o débito e o crédito.");
        if (amount <= 0 || amount > MaxAmount || decimal.Round(amount, 2) != amount)
            throw new DomainValidationException("Informe um valor positivo de até duas casas decimais.");

        return new JournalEntry
        {
            ClientId = month.ClientId,
            Period = month.Period,
            Id = id,
            EntryDate = entryDate,
            Description = history,
            DebitCode = debit,
            CreditCode = credit,
            Amount = amount,
            EvidenceId = evidenceId,
            CreatedById = actorId,
            CreatedAt = now,
        };
    }

    public JournalEntry Reverse(AccountingMonth month, Guid id, DateOnly reversalDate, string? reason,
        Guid actorId, DateTimeOffset now)
    {
        if (month.ClientId != ClientId || month.Period != Period)
            throw new DomainValidationException("O estorno deve pertencer à competência do lançamento original.");
        if (ReversesId is not null)
            throw new DomainConflictException("Este registro já é um estorno.");
        if (reversalDate < EntryDate)
            throw new DomainValidationException("A data do estorno deve ser igual ou posterior à data do lançamento original.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 240)
            throw new DomainValidationException("Informe o motivo do estorno com até 240 caracteres.");

        var reversal = Create(month, id, reversalDate, reason, CreditCode, DebitCode, Amount, EvidenceId, actorId, now);
        reversal.ReversesId = Id;
        return reversal;
    }
}

using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public sealed record JournalAccountMovement(string Code, decimal Debits, decimal Credits)
{
    public decimal NetDebit => Debits - Credits;
}

public sealed record JournalMovementSummary(IReadOnlyList<JournalAccountMovement> Accounts, decimal Total)
{
    public static JournalMovementSummary From(IEnumerable<JournalEntry> entries)
    {
        var totals = new Dictionary<string, (decimal Debits, decimal Credits)>(StringComparer.Ordinal);
        var total = 0m;
        foreach (var entry in entries)
        {
            var debit = totals.GetValueOrDefault(entry.DebitCode);
            totals[entry.DebitCode] = (debit.Debits + entry.Amount, debit.Credits);

            var credit = totals.GetValueOrDefault(entry.CreditCode);
            totals[entry.CreditCode] = (credit.Debits, credit.Credits + entry.Amount);
            total += entry.Amount;
        }

        var accounts = totals.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new JournalAccountMovement(pair.Key, pair.Value.Debits, pair.Value.Credits))
            .ToArray();
        return new JournalMovementSummary(accounts, total);
    }
}

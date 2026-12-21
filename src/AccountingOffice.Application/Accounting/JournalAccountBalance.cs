using AccountingOffice.Domain.Accounting;

namespace AccountingOffice.Application.Accounting;

public sealed record JournalAccountBalance(decimal OpeningNetDebit, decimal ClosingNetDebit,
    IReadOnlyDictionary<Guid, decimal> NetDebitAfterEntry)
{
    public static JournalAccountBalance From(string accountCode, decimal openingNetDebit, IEnumerable<JournalEntry> entries)
    {
        var current = openingNetDebit;
        var afterEntry = new Dictionary<Guid, decimal>();
        foreach (var entry in entries.Where(entry => entry.DebitCode == accountCode || entry.CreditCode == accountCode)
                     .OrderBy(entry => entry.EntryDate).ThenBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id))
        {
            current += entry.DebitCode == accountCode ? entry.Amount : -entry.Amount;
            afterEntry.Add(entry.Id, current);
        }

        return new JournalAccountBalance(openingNetDebit, current, afterEntry);
    }
}

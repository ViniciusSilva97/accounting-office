namespace AccountingOffice.Application.Routines;

public enum FiscalResponsibility
{
    All,
    Mine,
    Unassigned,
}

public static class FiscalPortfolioFilters
{
    public static IReadOnlyList<FiscalPortfolioRow> ByResponsibility(
        IReadOnlyList<FiscalPortfolioRow> rows, FiscalResponsibility responsibility, Guid actorId) =>
        responsibility switch
        {
            FiscalResponsibility.All => rows,
            FiscalResponsibility.Mine => rows.Where(row => row.AssigneeId == actorId).ToArray(),
            FiscalResponsibility.Unassigned => rows.Where(row => row.AssigneeId is null).ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(responsibility)),
        };
}

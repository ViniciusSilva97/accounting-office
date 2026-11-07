namespace AccountingOffice.Application.Routines;

public enum FiscalPortfolioStatus
{
    Overdue,
    InProgress,
    NotStarted,
    Completed,
}

public sealed record FiscalPortfolioRow(
    Guid ClientId,
    string ClientName,
    FiscalPortfolioStatus Status,
    int CompletedSteps,
    DateOnly? DueDate,
    string? AssigneeName);

public sealed record FiscalPortfolioSnapshot(DateOnly Period, IReadOnlyList<FiscalPortfolioRow> Rows);

public interface IFiscalPortfolioQuery
{
    Task<FiscalPortfolioSnapshot> ReadAsync(Guid actorId, DateOnly? period, CancellationToken ct);
}

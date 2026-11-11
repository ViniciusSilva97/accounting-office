namespace AccountingOffice.Application.Routines;

public enum FiscalPortfolioView
{
    Competence,
    DeadlineMonth,
    Upcoming,
    Overdue,
    Today,
}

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
    DateOnly Period,
    FiscalPortfolioStatus Status,
    int CompletedSteps,
    DateOnly? DueDate,
    string? AssigneeName,
    Guid? AssigneeId = null);

public sealed record FiscalPortfolioSnapshot(DateOnly Period, IReadOnlyList<FiscalPortfolioRow> Rows);

public interface IFiscalPortfolioQuery
{
    Task<FiscalPortfolioSnapshot> ReadAsync(Guid actorId, DateOnly? period, FiscalPortfolioView view, CancellationToken ct);
}

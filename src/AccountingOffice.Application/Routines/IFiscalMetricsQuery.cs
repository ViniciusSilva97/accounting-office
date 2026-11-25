namespace AccountingOffice.Application.Routines;

public sealed record FiscalMetricsTotals(int Clients, int NotStarted, int Started, int Completed, int Open,
    int Overdue, int DueToday, int WithoutDeadline, int Unassigned)
{
    public decimal? CompletionPercent => Started == 0 ? null : 100m * Completed / Started;
}
public sealed record FiscalSlaMetrics(int WithoutSla, int Tracking, int Overdue, int Met, int Breached, int Cancelled)
{
    public int WithSla => Tracking + Overdue + Met + Breached + Cancelled;
    public int WithResult => Met + Breached;
    public decimal? CompliancePercent => WithResult == 0 ? null : 100m * Met / WithResult;
}
public sealed record FiscalMetricsResponsibility(Guid? AssigneeId, string Name, bool IsActive,
    int Started, int Completed, int Open, int Overdue, int DueToday, int WithoutDeadline);
public sealed record FiscalMetricsSnapshot(DateOnly Period, DateOnly Today, DateTimeOffset SampledAt,
    string TimezoneId, FiscalMetricsTotals Totals, IReadOnlyList<FiscalMetricsResponsibility> Rows,
    int Page, bool HasNext, int ResponsibilityCount, FiscalSlaMetrics Sla);

public interface IFiscalMetricsQuery
{
    Task<FiscalMetricsSnapshot> ReadAsync(Guid actorId, DateOnly? period, int page, CancellationToken ct);
}

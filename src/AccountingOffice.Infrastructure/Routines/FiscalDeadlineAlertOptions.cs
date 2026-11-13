namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalDeadlineAlertOptions
{
    public const string SectionName = "FiscalDeadlineAlerts";
    public bool Enabled { get; set; }
    public bool EscalateUnassigned { get; set; }
    public int PollIntervalSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 100;
}

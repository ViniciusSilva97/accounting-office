namespace AccountingOffice.Infrastructure.Routines;

public sealed class FiscalAutomationOptions
{
    public const string SectionName = "FiscalAutomation";
    public bool Enabled { get; set; }
    public int PollIntervalSeconds { get; set; } = 60;
    public int BatchSize { get; set; } = 20;
}

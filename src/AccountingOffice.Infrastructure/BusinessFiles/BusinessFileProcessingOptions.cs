namespace AccountingOffice.Infrastructure.BusinessFiles;

public sealed class BusinessFileProcessingOptions
{
    public const string SectionName = "BusinessFileProcessing";

    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 2;
    public int BatchSize { get; set; } = 10;
}

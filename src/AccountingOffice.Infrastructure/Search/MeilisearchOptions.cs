namespace AccountingOffice.Infrastructure.Search;

public sealed class MeilisearchOptions
{
    public const string SectionName = "Search";

    public bool Enabled { get; set; }
    public string Url { get; set; } = "http://localhost:7700";
    public string MasterKey { get; set; } = string.Empty;
    public string IndexUid { get; set; } = "accounting-office";
    public int SyncIntervalSeconds { get; set; } = 5;
}

namespace AccountingOffice.Infrastructure.Recordings;

public sealed class RecordingCaptureOptions
{
    public bool Enabled { get; set; }
    public bool FinalizationEnabled { get; set; }
    public bool HistoryEnabled { get; set; }
    public bool CleanupEnabled { get; set; }
    public bool AutomaticRetentionEnabled { get; set; }
    public int RetentionDays { get; set; } = 30;
    public int ValidationTimeoutSeconds { get; set; } = 180;
    public string RootPath { get; set; } = "App_Data/recordings";
    public long MaximumRecordingBytes { get; set; } = 268435456;
    public long OfficeQuotaBytes { get; set; } = 1073741824;
    public const int MaximumChunkBytes = 2097152;
}


namespace AccountingOffice.Infrastructure.Recordings;

public sealed class RecordingCaptureOptions
{
    public bool Enabled { get; set; }
    public string RootPath { get; set; } = "App_Data/recordings";
    public long MaximumRecordingBytes { get; set; } = 268435456;
    public long OfficeQuotaBytes { get; set; } = 1073741824;
    public const int MaximumChunkBytes = 2097152;
}

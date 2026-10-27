namespace AccountingOffice.Infrastructure.Storage;

public sealed class ClientDocumentStorageOptions
{
    public const string SectionName = "DocumentStorage";

    public string RootPath { get; set; } = "/var/lib/accounting-office/documents";
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;
}


namespace AccountingOffice.Infrastructure.Storage;

public sealed class BusinessFileStorageOptions
{
    public const string SectionName = "BusinessFileStorage";

    public string RootPath { get; set; } =
        "/var/lib/accounting-office/documents/business-files";

    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;
}


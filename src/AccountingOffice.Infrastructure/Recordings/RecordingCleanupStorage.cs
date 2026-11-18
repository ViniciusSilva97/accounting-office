using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace AccountingOffice.Infrastructure.Recordings;

public sealed partial class RecordingCleanupStorage(IOptions<RecordingCaptureOptions> options)
{
    internal FileStream? TryExclusive(Guid id) => new RecordingStorageGate(options).TryExclusive(id);

    // Caller holds the exclusive storage gate until the database commits the quota release.
    internal void RemoveFiles(Guid id)
    {
        var path = Path.Combine(Path.GetFullPath(options.Value.RootPath), id.ToString("N"));
        var files = new List<string>();
        string? finalization = null;
        FileAttributes? attributes;
        try { attributes = File.GetAttributes(path); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { attributes = null; }
        if (attributes is not null)
        {
            RecordingStorageGate.RejectLink(path);
            if ((attributes.Value & FileAttributes.Directory) == 0) throw new IOException("Diretório de gravação inválido.");
            foreach (var entry in Directory.EnumerateFileSystemEntries(path).Take(4097))
            {
                RecordingStorageGate.RejectLink(entry);
                if (Path.GetFileName(entry) == "finalization" && Directory.Exists(entry))
                {
                    finalization = entry;
                    foreach (var file in Directory.EnumerateFileSystemEntries(entry).Take(7))
                    {
                        RecordingStorageGate.RejectLink(file);
                        if (Directory.Exists(file) || !AttemptName().IsMatch(Path.GetFileName(file)))
                            throw new IOException("Arquivo de processamento não reconhecido.");
                        files.Add(file);
                    }
                }
                else
                {
                    if (Directory.Exists(entry) || !UploadName().IsMatch(Path.GetFileName(entry)))
                        throw new IOException("Arquivo de gravação não reconhecido.");
                    files.Add(entry);
                }
                if (files.Count > 4096) throw new IOException("A gravação exige revisão do armazenamento.");
            }
        }
        // Fence delayed writers even if their database connection was lost before they reached storage.
        new RecordingStorageGate(options).MarkRemoved(id);
        foreach (var file in files) File.Delete(file);
        if (finalization is not null) Directory.Delete(finalization);
        if (Directory.Exists(path)) Directory.Delete(path);
    }

    [GeneratedRegex(@"^(?:[0-9]{6}\.[a-f0-9]{64}\.chunk|\.[a-f0-9]{32}\.partial)$", RegexOptions.CultureInvariant)]
    private static partial Regex UploadName();
    [GeneratedRegex(@"^attempt-0[1-3]\.(?:webm|partial)$", RegexOptions.CultureInvariant)]
    private static partial Regex AttemptName();
}

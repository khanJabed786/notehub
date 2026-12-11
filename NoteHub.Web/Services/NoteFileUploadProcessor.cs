using NoteHub.Infrastructure.Services;

namespace NoteHub.Web.Services;

public sealed record PreparedNoteFile(
    string OriginalFileName,
    string ContentType,
    string StoredPath,
    string Sha256,
    long SizeBytes,
    int SortOrder,
    bool IsPrimaryPdf);

public sealed record PreparedNoteFilesResult(
    IReadOnlyList<PreparedNoteFile> Files,
    string? Error)
{
    public bool IsValid => Error is null;
}

public sealed class NoteFileUploadProcessor(IPdfStorageService storage)
{
    public const int MaximumFiles = 12;
    public const long MaximumFileBytes = 4 * 1024 * 1024;
    public const long MaximumTotalBytes = 4 * 1024 * 1024;

    public async Task<PreparedNoteFilesResult> ProcessAsync(
        IReadOnlyCollection<IFormFile> submittedFiles,
        bool quarantine,
        CancellationToken cancellationToken,
        FileStorageTarget target = FileStorageTarget.UserCloudinary)
    {
        var files = submittedFiles.Where(x => x.Length > 0).ToList();
        if (files.Count == 0)
        {
            return new([], "Choose at least one PDF, image, or Office document.");
        }
        if (files.Count > MaximumFiles)
        {
            return new([], $"Upload no more than {MaximumFiles} files at once.");
        }
        if (files.Any(x => x.Length > MaximumFileBytes) || files.Sum(x => x.Length) > MaximumTotalBytes)
        {
            return new([], "Each file must be 4 MB or smaller, and the total upload must be 4 MB or smaller.");
        }

        var prepared = new List<PreparedNoteFile>(files.Count);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            StoredFileValidationResult validation;
            try
            {
                validation = await storage.ValidateAndStoreFileAsync(file, quarantine, cancellationToken, target);
            }
            catch
            {
                await DeletePreparedFilesAsync(prepared, CancellationToken.None);
                throw;
            }
            if (!validation.IsValid || validation.StoredPath is null ||
                validation.Sha256 is null || validation.ContentType is null)
            {
                if (validation.StoredPath is not null)
                {
                    await storage.DeleteAsync(validation.StoredPath, cancellationToken);
                }
                await DeletePreparedFilesAsync(prepared, cancellationToken);
                return new([], validation.Error ?? "The uploaded file could not be validated.");
            }

            if (!hashes.Add(validation.Sha256))
            {
                await storage.DeleteAsync(validation.StoredPath, cancellationToken);
                await DeletePreparedFilesAsync(prepared, cancellationToken);
                return new([], "The same file was selected more than once.");
            }

            var originalFileName = Path.GetFileName(file.FileName.Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(originalFileName))
            {
                originalFileName = $"file-{prepared.Count + 1}";
            }
            prepared.Add(new PreparedNoteFile(
                originalFileName.Length > 255 ? originalFileName[^255..] : originalFileName,
                validation.ContentType,
                validation.StoredPath,
                validation.Sha256,
                file.Length,
                prepared.Count,
                validation.ContentType == "application/pdf" && prepared.All(x => !x.IsPrimaryPdf)));
        }

        return new(prepared, null);
    }

    public async Task DeletePreparedFilesAsync(
        IEnumerable<PreparedNoteFile> files,
        CancellationToken cancellationToken)
    {
        foreach (var path in files.Select(x => x.StoredPath).Distinct(StringComparer.Ordinal))
        {
            await storage.DeleteAsync(path, cancellationToken);
        }
    }
}

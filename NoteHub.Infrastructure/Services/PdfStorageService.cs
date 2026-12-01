using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NoteHub.Infrastructure.Data;

namespace NoteHub.Infrastructure.Services;

public sealed record PdfValidationResult(bool IsValid, string? Sha256, string? StoredPath, string? Error);

public interface IPdfStorageService
{
    Task<PdfValidationResult> ValidateAndStoreAsync(IFormFile file, bool quarantine, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ZipPdfResult>> ExtractPdfEntriesAsync(IFormFile zip, string quarantineRoot, CancellationToken cancellationToken = default);
    string ResolveAbsolutePath(string storedPath);
}

public sealed record ZipPdfResult(string FileName, byte[] Content, string? Error);

public sealed class PdfStorageService(
    IConfiguration configuration,
    NoteHubDbContext db,
    IWebHostEnvironment environment) : IPdfStorageService
{
    private const long MaxPdfBytes = 25 * 1024 * 1024;
    private const long MaxZipBytes = 100 * 1024 * 1024;
    private const int MaxZipEntries = 500;
    private const long MaxUncompressedBytes = 250 * 1024 * 1024;

    public async Task<PdfValidationResult> ValidateAndStoreAsync(IFormFile file, bool quarantine, CancellationToken cancellationToken = default)
    {
        if (file.Length <= 0 || file.Length > MaxPdfBytes)
        {
            return new(false, null, null, "PDF must be between 1 byte and 25 MB.");
        }
        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new(false, null, null, "Only PDF files are allowed.");
        }

        await using var stream = file.OpenReadStream();
        var signature = new byte[5];
        var read = await stream.ReadAsync(signature, cancellationToken);
        if (read < 5 || !signature.AsSpan().SequenceEqual("%PDF-"u8))
        {
            return new(false, null, null, "The file signature is not a valid PDF.");
        }

        stream.Position = 0;
        using var sha = SHA256.Create();
        var hash = await sha.ComputeHashAsync(stream, cancellationToken);
        var hex = Convert.ToHexString(hash).ToLowerInvariant();

        var duplicate = await db.Notes.AsNoTracking().AnyAsync(x => x.Sha256 == hex, cancellationToken)
            || await db.AnonymousSubmissions.AsNoTracking().AnyAsync(x => x.Sha256 == hex, cancellationToken);
        if (duplicate)
        {
            return new(false, hex, null, "A file with this SHA-256 hash has already been submitted or uploaded.");
        }

        stream.Position = 0;
        var root = ResolveAbsolutePath(Path.Combine(
            configuration["PrivateStorage:Root"] ?? "App_Data/private",
            quarantine ? "quarantine" : "notes"));
        Directory.CreateDirectory(root);
        var relativeName = $"{Guid.NewGuid():N}.pdf";
        var fullPath = Path.Combine(root, relativeName);
        await using var destination = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await stream.CopyToAsync(destination, cancellationToken);

        return new(true, hex, Path.GetFullPath(fullPath), null);
    }

    public string ResolveAbsolutePath(string storedPath)
    {
        return Path.IsPathRooted(storedPath)
            ? Path.GetFullPath(storedPath)
            : Path.GetFullPath(storedPath, environment.ContentRootPath);
    }

    public async Task<IReadOnlyList<ZipPdfResult>> ExtractPdfEntriesAsync(IFormFile zip, string quarantineRoot, CancellationToken cancellationToken = default)
    {
        var results = new List<ZipPdfResult>();
        if (zip.Length <= 0 || zip.Length > MaxZipBytes)
        {
            results.Add(new ZipPdfResult(zip.FileName, Array.Empty<byte>(), "ZIP must be between 1 byte and 100 MB."));
            return results;
        }
        if (!string.Equals(Path.GetExtension(zip.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            results.Add(new ZipPdfResult(zip.FileName, Array.Empty<byte>(), "Only ZIP archives are allowed."));
            return results;
        }

        await using var archiveStream = zip.OpenReadStream();
        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: false);
        if (archive.Entries.Count > MaxZipEntries)
        {
            results.Add(new ZipPdfResult(zip.FileName, Array.Empty<byte>(), "ZIP exceeds the maximum entry count."));
            return results;
        }

        long totalSize = 0;
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }
            var fileName = Path.GetFileName(entry.FullName);
            if (fileName != entry.FullName.Replace('/', '\\').Split('\\').Last())
            {
                results.Add(new ZipPdfResult(entry.FullName, Array.Empty<byte>(), "Unsafe path traversal detected."));
                continue;
            }
            if (!string.Equals(Path.GetExtension(fileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (entry.Length <= 0 || entry.Length > MaxPdfBytes)
            {
                results.Add(new ZipPdfResult(fileName, Array.Empty<byte>(), "PDF entry exceeds the 25 MB limit."));
                continue;
            }

            totalSize += entry.Length;
            if (totalSize > MaxUncompressedBytes)
            {
                results.Add(new ZipPdfResult(zip.FileName, Array.Empty<byte>(), "ZIP exceeds the maximum uncompressed size."));
                break;
            }

            await using var entryStream = entry.Open();
            using var memory = new MemoryStream(checked((int)entry.Length));
            await entryStream.CopyToAsync(memory, cancellationToken);
            var content = memory.ToArray();
            if (content.Length < 5 || !content.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
            {
                results.Add(new ZipPdfResult(fileName, Array.Empty<byte>(), "PDF signature validation failed."));
                continue;
            }
            results.Add(new ZipPdfResult(fileName, content, null));
        }
        return results;
    }
}

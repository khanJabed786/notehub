using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NoteHub.Infrastructure.Data;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using System.Net;
using Microsoft.Extensions.Hosting;
using Amazon.S3;
using Amazon.S3.Model;

namespace NoteHub.Infrastructure.Services;

public sealed record PdfValidationResult(bool IsValid, string? Sha256, string? StoredPath, string? Error);
public sealed record StoredFileValidationResult(
    bool IsValid,
    string? Sha256,
    string? StoredPath,
    string? ContentType,
    string? Error);

public interface IPdfStorageService
{
    bool IsCloudinaryConfigured { get; }
    Task<bool> IsAdminCloudinaryUploadEnabledAsync(CancellationToken cancellationToken = default);
    bool IsR2Configured { get; }
    Task<bool> IsR2UploadEnabledAsync(CancellationToken cancellationToken = default);
    Task<PdfValidationResult> ValidateAndStoreAsync(
        IFormFile file,
        bool quarantine,
        CancellationToken cancellationToken = default,
        FileStorageTarget target = FileStorageTarget.UserCloudinary);
    Task<StoredFileValidationResult> ValidateAndStoreFileAsync(
        IFormFile file,
        bool quarantine,
        CancellationToken cancellationToken = default,
        FileStorageTarget target = FileStorageTarget.UserCloudinary);
    Task<IReadOnlyList<ZipPdfResult>> ExtractPdfEntriesAsync(IFormFile zip, string quarantineRoot, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(string storedPath, CancellationToken cancellationToken = default);
    Task<Stream> OpenReadAsync(string storedPath, CancellationToken cancellationToken = default);
    Task DeleteAsync(string storedPath, CancellationToken cancellationToken = default);
    string ResolveAbsolutePath(string storedPath);
}

public enum FileStorageTarget
{
    UserCloudinary,
    AdminCloudinary,
    AdminR2
}

public sealed record ZipPdfResult(string FileName, byte[] Content, string? Error);

public sealed class PdfStorageService(
    IConfiguration configuration,
    NoteHubDbContext db,
    IWebHostEnvironment environment,
    IHttpClientFactory httpClientFactory) : IPdfStorageService, IDisposable
{
    public const string AdminCloudinaryUploadsEnabledSettingKey = "Storage:AdminCloudinaryUploadsEnabled";
    public const string R2UploadEnabledSettingKey = "Storage:AdminR2UploadsEnabled";
    private const long MaxFileBytes = 25 * 1024 * 1024;
    private const long MaxPdfBytes = MaxFileBytes;
    private const long MaxZipBytes = 100 * 1024 * 1024;
    private const int MaxZipEntries = 500;
    private const long MaxUncompressedBytes = 250 * 1024 * 1024;
    private const string CloudinaryPathPrefix = "cloudinary:";
    private const string R2PathPrefix = "r2:";
    private readonly Cloudinary? cloudinary = CreateCloudinary(configuration, environment);
    private readonly R2Settings? r2Settings = CreateR2Settings(configuration);
    private readonly AmazonS3Client? r2Client = CreateR2Client(configuration);

    public bool IsCloudinaryConfigured => cloudinary is not null;
    public bool IsR2Configured => r2Client is not null && r2Settings is not null;

    public async Task<bool> IsAdminCloudinaryUploadEnabledAsync(CancellationToken cancellationToken = default)
    {
        var storedValue = await db.SiteSettings.AsNoTracking()
            .Where(x => x.Key == AdminCloudinaryUploadsEnabledSettingKey)
            .Select(x => x.Value)
            .SingleOrDefaultAsync(cancellationToken);
        if (storedValue is null)
        {
            return false;
        }
        if (!bool.TryParse(storedValue, out var enabled))
        {
            throw new InvalidOperationException(
                $"The {AdminCloudinaryUploadsEnabledSettingKey} site setting must be either true or false.");
        }
        return enabled;
    }

    public async Task<bool> IsR2UploadEnabledAsync(CancellationToken cancellationToken = default)
    {
        var storedValue = await db.SiteSettings.AsNoTracking()
            .Where(x => x.Key == R2UploadEnabledSettingKey)
            .Select(x => x.Value)
            .SingleOrDefaultAsync(cancellationToken);
        if (storedValue is null)
        {
            return false;
        }
        if (!bool.TryParse(storedValue, out var enabled))
        {
            throw new InvalidOperationException(
                $"The {R2UploadEnabledSettingKey} site setting must be either true or false.");
        }
        return enabled;
    }

    public async Task<PdfValidationResult> ValidateAndStoreAsync(
        IFormFile file,
        bool quarantine,
        CancellationToken cancellationToken = default,
        FileStorageTarget target = FileStorageTarget.UserCloudinary)
    {
        if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new(false, null, null, "Only PDF files are allowed.");
        }

        var result = await ValidateAndStoreFileAsync(file, quarantine, cancellationToken, target);
        return new(result.IsValid, result.Sha256, result.StoredPath, result.Error);
    }

    public async Task<StoredFileValidationResult> ValidateAndStoreFileAsync(
        IFormFile file,
        bool quarantine,
        CancellationToken cancellationToken = default,
        FileStorageTarget target = FileStorageTarget.UserCloudinary)
    {
        if (file.Length <= 0 || file.Length > MaxFileBytes)
        {
            return new(false, null, null, null, "Each file must be between 1 byte and 25 MB.");
        }

        var validation = await UploadFileFormatValidator.ValidateAsync(file, cancellationToken);
        if (validation.ContentType is null)
        {
            return new(false, null, null, null, validation.Error);
        }

        await using var stream = file.OpenReadStream();
        using var sha = SHA256.Create();
        var hash = await sha.ComputeHashAsync(stream, cancellationToken);
        var hex = Convert.ToHexString(hash).ToLowerInvariant();

        var duplicate = await db.Notes.AsNoTracking().AnyAsync(x => x.Sha256 == hex, cancellationToken)
            || await db.AnonymousSubmissions.AsNoTracking().AnyAsync(x => x.Sha256 == hex, cancellationToken)
            || await db.NoteAttachments.AsNoTracking().AnyAsync(x => x.Sha256 == hex, cancellationToken)
            || await db.AnonymousSubmissionAttachments.AsNoTracking().AnyAsync(x => x.Sha256 == hex, cancellationToken);
        if (duplicate)
        {
            return new(false, hex, null, validation.ContentType, "A file with this SHA-256 hash has already been submitted or uploaded.");
        }

        stream.Position = 0;
        if (target == FileStorageTarget.AdminR2)
        {
            if (r2Client is null || r2Settings is null)
            {
                throw new InvalidOperationException(
                    "Admin uploads require Cloudflare R2. Configure CloudflareR2:AccountId, AccessKeyId, SecretAccessKey, and BucketName.");
            }
            if (!await IsR2UploadEnabledAsync(cancellationToken))
            {
                throw new InvalidOperationException("Admin uploads to Cloudflare R2 are disabled in the admin dashboard.");
            }

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var objectKey = $"notehub/{(quarantine ? "quarantine" : "notes")}/{Guid.NewGuid():N}{extension}";
            await r2Client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = r2Settings.BucketName,
                Key = objectKey,
                InputStream = stream,
                ContentType = validation.ContentType
            }, cancellationToken);
            return new(true, hex, R2PathPrefix + objectKey, validation.ContentType, null);
        }

        if (target == FileStorageTarget.AdminCloudinary)
        {
            if (cloudinary is null)
            {
                throw new InvalidOperationException(
                    "Admin uploads require Cloudinary. Configure Cloudinary:CloudName, ApiKey, and ApiSecret.");
            }
            if (!await IsAdminCloudinaryUploadEnabledAsync(cancellationToken))
            {
                throw new InvalidOperationException("Admin uploads to Cloudinary are disabled in the admin dashboard.");
            }
        }

        if (cloudinary is not null)
        {
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var publicId = $"notehub/{(quarantine ? "quarantine" : "notes")}/{Guid.NewGuid():N}{extension}";
            var upload = new RawUploadParams
            {
                File = new FileDescription(Path.GetFileName(file.FileName), stream),
                PublicId = publicId,
                Type = "authenticated",
                AccessMode = "authenticated",
                Overwrite = false,
                UseFilename = false
            };
            var result = await cloudinary.UploadAsync(upload, cancellationToken: cancellationToken);
            if (result.Error is not null || string.IsNullOrWhiteSpace(result.PublicId))
            {
                throw new InvalidOperationException($"Cloudinary file upload failed: {result.Error?.Message ?? "No asset ID was returned."}");
            }
            return new(true, hex, CloudinaryPathPrefix + result.PublicId, validation.ContentType, null);
        }

        var root = ResolveAbsolutePath(Path.Combine(
            configuration["PrivateStorage:Root"] ?? "App_Data/private",
            quarantine ? "quarantine" : "notes"));
        Directory.CreateDirectory(root);
        var relativeName = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        var fullPath = Path.Combine(root, relativeName);
        await using var destination = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await stream.CopyToAsync(destination, cancellationToken);
        return new(true, hex, Path.GetFullPath(fullPath), validation.ContentType, null);
    }

    public async Task<bool> ExistsAsync(string storedPath, CancellationToken cancellationToken = default)
    {
        if (IsR2Path(storedPath))
        {
            var (client, settings) = GetR2Client();
            try
            {
                await client.GetObjectMetadataAsync(settings.BucketName, GetR2Key(storedPath), cancellationToken);
                return true;
            }
            catch (AmazonS3Exception exception) when (IsMissingR2Object(exception))
            {
                return false;
            }
        }
        if (!IsCloudinaryPath(storedPath))
        {
            return File.Exists(ResolveAbsolutePath(storedPath));
        }

        try
        {
            await using var stream = await OpenReadAsync(storedPath, cancellationToken);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    public async Task<Stream> OpenReadAsync(string storedPath, CancellationToken cancellationToken = default)
    {
        if (IsR2Path(storedPath))
        {
            var (client, settings) = GetR2Client();
            try
            {
                var r2Response = await client.GetObjectAsync(
                    settings.BucketName,
                    GetR2Key(storedPath),
                    cancellationToken);
                return new ResponseOwnedStream(r2Response.ResponseStream, r2Response);
            }
            catch (AmazonS3Exception exception) when (IsMissingR2Object(exception))
            {
                throw new FileNotFoundException("The private file was not found in Cloudflare R2.", GetR2Key(storedPath), exception);
            }
        }
        if (!IsCloudinaryPath(storedPath))
        {
            return new FileStream(ResolveAbsolutePath(storedPath), FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        if (cloudinary is null)
        {
            throw new InvalidOperationException("Cloudinary storage is not configured for this application.");
        }

        var publicId = storedPath[CloudinaryPathPrefix.Length..];
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds();
        var signedUrl = cloudinary.DownloadPrivate(
            publicId,
            attachment: false,
            format: null,
            type: "authenticated",
            expiresAt: expiresAt,
            resourceType: "raw",
            transformation: null,
            targetFilename: null);
        var response = await httpClientFactory.CreateClient().GetAsync(
            signedUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            response.Dispose();
            throw new FileNotFoundException("The private PDF was not found in Cloudinary.", publicId);
        }
        try
        {
            response.EnsureSuccessStatusCode();
            return new ResponseOwnedStream(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                response);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    public async Task DeleteAsync(string storedPath, CancellationToken cancellationToken = default)
    {
        if (IsR2Path(storedPath))
        {
            var (client, settings) = GetR2Client();
            await client.DeleteObjectAsync(settings.BucketName, GetR2Key(storedPath), cancellationToken);
            return;
        }
        if (!IsCloudinaryPath(storedPath))
        {
            var path = ResolveAbsolutePath(storedPath);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            return;
        }
        if (cloudinary is null)
        {
            throw new InvalidOperationException("Cloudinary storage is not configured for this application.");
        }

        var result = await cloudinary.DestroyAsync(new DeletionParams(storedPath[CloudinaryPathPrefix.Length..])
        {
            ResourceType = ResourceType.Raw,
            Type = "authenticated"
        });
        if (result.Error is not null)
        {
            throw new InvalidOperationException($"Cloudinary PDF deletion failed: {result.Error.Message}");
        }
    }

    public string ResolveAbsolutePath(string storedPath)
    {
        if (IsCloudinaryPath(storedPath) || IsR2Path(storedPath))
        {
            throw new InvalidOperationException("Cloud storage identifiers are not local file paths.");
        }
        return Path.IsPathRooted(storedPath)
            ? Path.GetFullPath(storedPath)
            : Path.GetFullPath(storedPath, environment.ContentRootPath);
    }

    private static bool IsCloudinaryPath(string storedPath) =>
        storedPath.StartsWith(CloudinaryPathPrefix, StringComparison.Ordinal);

    private static bool IsR2Path(string storedPath) =>
        storedPath.StartsWith(R2PathPrefix, StringComparison.Ordinal);

    private (AmazonS3Client Client, R2Settings Settings) GetR2Client() =>
        r2Client is not null && r2Settings is not null
            ? (r2Client, r2Settings)
            : throw new InvalidOperationException(
                "This file is stored in Cloudflare R2, but CloudflareR2 credentials are not configured.");

    private static string GetR2Key(string storedPath) => storedPath[R2PathPrefix.Length..];

    private static bool IsMissingR2Object(AmazonS3Exception exception) =>
        exception.StatusCode == HttpStatusCode.NotFound ||
        exception.ErrorCode is "NoSuchKey" or "NotFound";

    private sealed record R2Settings(string BucketName);

    private static R2Settings? CreateR2Settings(IConfiguration configuration)
    {
        var values = new[]
        {
            configuration["CloudflareR2:AccountId"],
            configuration["CloudflareR2:AccessKeyId"],
            configuration["CloudflareR2:SecretAccessKey"],
            configuration["CloudflareR2:BucketName"]
        };
        var configuredCount = values.Count(value => !string.IsNullOrWhiteSpace(value));
        if (configuredCount == 0)
        {
            return null;
        }
        if (configuredCount != values.Length)
        {
            throw new InvalidOperationException(
                "Cloudflare R2 requires AccountId, AccessKeyId, SecretAccessKey, and BucketName to be configured together.");
        }
        return new R2Settings(values[3]!);
    }

    private static AmazonS3Client? CreateR2Client(IConfiguration configuration)
    {
        var settings = CreateR2Settings(configuration);
        if (settings is null)
        {
            return null;
        }

        var accountId = configuration["CloudflareR2:AccountId"]!;
        var credentials = new Amazon.Runtime.BasicAWSCredentials(
            configuration["CloudflareR2:AccessKeyId"]!,
            configuration["CloudflareR2:SecretAccessKey"]!);
        var clientConfiguration = new AmazonS3Config
        {
            ServiceURL = $"https://{accountId}.r2.cloudflarestorage.com",
            AuthenticationRegion = "auto",
            ForcePathStyle = true
        };
        return new AmazonS3Client(credentials, clientConfiguration);
    }

    private static Cloudinary? CreateCloudinary(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var cloudName = configuration["Cloudinary:CloudName"];
        var apiKey = configuration["Cloudinary:ApiKey"];
        var apiSecret = configuration["Cloudinary:ApiSecret"];
        var configuredCount = new[] { cloudName, apiKey, apiSecret }.Count(value => !string.IsNullOrWhiteSpace(value));
        if (configuredCount == 0)
        {
            if (!string.Equals(environment.EnvironmentName, Environments.Development, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Cloudinary:CloudName, Cloudinary:ApiKey, and Cloudinary:ApiSecret must be configured outside Development.");
            }
            return null;
        }
        if (configuredCount != 3)
        {
            throw new InvalidOperationException("Cloudinary requires CloudName, ApiKey, and ApiSecret to be configured together.");
        }

        return new Cloudinary(new Account(cloudName, apiKey, apiSecret));
    }

    private sealed class ResponseOwnedStream(Stream inner, IDisposable owner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                owner.Dispose();
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            owner.Dispose();
            GC.SuppressFinalize(this);
        }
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

    public void Dispose() => r2Client?.Dispose();
}

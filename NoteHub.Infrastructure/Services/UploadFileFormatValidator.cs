using System.IO.Compression;
using Microsoft.AspNetCore.Http;

namespace NoteHub.Infrastructure.Services;

public static class UploadFileFormatValidator
{
    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] OleSignature = [208, 207, 17, 224, 161, 177, 26, 225];

    public static async Task<(string? ContentType, string? Error)> ValidateAsync(
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var contentType = extension switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".ppt" => "application/vnd.ms-powerpoint",
            ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            _ => null
        };
        if (contentType is null)
        {
            return (null, "Allowed files: PDF, PNG, JPG, JPEG, WebP, GIF, DOC, DOCX, PPT, PPTX, XLS, and XLSX.");
        }

        await using var stream = file.OpenReadStream();
        var signature = new byte[12];
        var read = await stream.ReadAsync(signature, cancellationToken);
        var validSignature = extension switch
        {
            ".pdf" => StartsWith(signature, read, PdfSignature),
            ".png" => StartsWith(signature, read, PngSignature),
            ".jpg" or ".jpeg" => read >= 3 && signature[0] == 255 && signature[1] == 216 && signature[2] == 255,
            ".webp" => read >= 12 &&
                signature.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                signature.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            ".gif" => read >= 6 &&
                (signature.AsSpan(0, 6).SequenceEqual("GIF87a"u8) ||
                 signature.AsSpan(0, 6).SequenceEqual("GIF89a"u8)),
            ".doc" or ".ppt" or ".xls" => StartsWith(signature, read, OleSignature),
            ".docx" => await IsOpenXmlDocumentAsync(stream, "word/document.xml", cancellationToken),
            ".pptx" => await IsOpenXmlDocumentAsync(stream, "ppt/presentation.xml", cancellationToken),
            ".xlsx" => await IsOpenXmlDocumentAsync(stream, "xl/workbook.xml", cancellationToken),
            _ => false
        };

        return validSignature
            ? (contentType, null)
            : (null, "The file content does not match a supported file format.");
    }

    public static bool IsImage(string contentType) => contentType.StartsWith("image/", StringComparison.Ordinal);

    public static bool IsInlinePreviewAllowed(string contentType) =>
        contentType == "application/pdf" || IsImage(contentType);

    private static bool StartsWith(byte[] buffer, int length, byte[] signature) =>
        length >= signature.Length && buffer.AsSpan(0, signature.Length).SequenceEqual(signature);

    private static async Task<bool> IsOpenXmlDocumentAsync(
        Stream stream,
        string expectedDocumentPart,
        CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
        {
            return false;
        }

        try
        {
            stream.Position = 0;
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count > 10_000)
            {
                return false;
            }

            var names = archive.Entries.Select(x => x.FullName).ToHashSet(StringComparer.Ordinal);
            cancellationToken.ThrowIfCancellationRequested();
            return names.Contains("[Content_Types].xml") && names.Contains(expectedDocumentPart);
        }
        catch (InvalidDataException)
        {
            return false;
        }
        finally
        {
            stream.Position = 0;
        }
    }
}

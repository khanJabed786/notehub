using System.IO.Compression;
using Microsoft.AspNetCore.Http;
using NoteHub.Infrastructure.Services;

namespace NoteHub.Tests;

public sealed class UploadFileFormatValidatorTests
{
    [Fact]
    public async Task OpenXmlValidationRequiresPackagePartForMatchingExtension()
    {
        var mismatched = await ValidateOpenXmlAsync("notes.docx", "ppt/presentation.xml");
        var matching = await ValidateOpenXmlAsync("notes.docx", "word/document.xml");

        Assert.Null(mismatched.ContentType);
        Assert.NotNull(mismatched.Error);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", matching.ContentType);
        Assert.Null(matching.Error);
    }

    private static async Task<(string? ContentType, string? Error)> ValidateOpenXmlAsync(
        string fileName,
        string documentPart)
    {
        using var content = new MemoryStream();
        using (var archive = new ZipArchive(content, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("[Content_Types].xml");
            archive.CreateEntry(documentPart);
        }

        content.Position = 0;
        var file = new FormFile(content, 0, content.Length, "Files", fileName);
        return await UploadFileFormatValidator.ValidateAsync(file);
    }
}

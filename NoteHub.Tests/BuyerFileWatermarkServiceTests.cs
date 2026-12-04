using DocumentFormat.OpenXml.Packaging;
using ImageMagick;
using NoteHub.Web.Services;
using OnePdf;
using SkiaSharp;
using Spreadsheet = DocumentFormat.OpenXml.Spreadsheet;
using Word = DocumentFormat.OpenXml.Wordprocessing;
using Presentation = DocumentFormat.OpenXml.Presentation;

namespace NoteHub.Tests;

public sealed class BuyerFileWatermarkServiceTests
{
    private readonly BuyerFileWatermarkService service = new();

    [Fact]
    public async Task PdfWatermarkPreservesThePageCountAndChangesTheFile()
    {
        using var source = new MemoryStream();
        using (var document = PdfDocument.CreateEmpty(new PdfOpenOptions { AllowEditing = true }))
        {
            document.InsertBlankPage(0, 612, 792);
            document.Save(source);
        }

        var original = source.ToArray();
        var result = await service.ApplyAsync(
            new MemoryStream(original),
            "notes.pdf",
            "buyer@example.com",
            CancellationToken.None);

        using var watermarked = PdfDocument.Open(result.Content, new PdfOpenOptions());
        Assert.Equal(1, watermarked.PageCount);
        Assert.Contains("buyer@example.com | notehubmu.com", watermarked.Pages[0].ExtractText().Text);
        Assert.False(original.SequenceEqual(result.Content));
    }

    [Fact]
    public async Task PngWatermarkRemainsAReadablePng()
    {
        using var bitmap = new SKBitmap(320, 200);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        var original = encoded.ToArray();

        var result = await service.ApplyAsync(
            new MemoryStream(original),
            "notes.png",
            "buyer@example.com",
            CancellationToken.None);

        using var decoded = SKBitmap.Decode(result.Content);
        Assert.NotNull(decoded);
        Assert.Equal("image/png", result.ContentType);
        Assert.False(original.SequenceEqual(result.Content));
    }

    [Fact]
    public async Task AnimatedGifKeepsAllFramesAndWatermarksThem()
    {
        using var source = new MemoryStream();
        using (var frames = new MagickImageCollection())
        {
            frames.Add(new MagickImage(MagickColors.Red, 64, 64));
            frames.Add(new MagickImage(MagickColors.Blue, 64, 64));
            frames.Write(source, MagickFormat.Gif);
        }

        var original = source.ToArray();
        var result = await service.ApplyAsync(
            new MemoryStream(original),
            "notes.gif",
            "buyer@example.com",
            CancellationToken.None);

        using var watermarked = new MagickImageCollection(result.Content);
        Assert.Equal(2, watermarked.Count);
        Assert.False(original.SequenceEqual(result.Content));
        Assert.Equal("image/gif", result.ContentType);
    }

    [Fact]
    public async Task WordDocumentAddsBuyerWatermarkToHeaders()
    {
        using var source = new MemoryStream();
        using (var document = WordprocessingDocument.Create(
            source,
            DocumentFormat.OpenXml.WordprocessingDocumentType.Document,
            true))
        {
            var mainPart = document.AddMainDocumentPart();
            mainPart.Document = new Word.Document(new Word.Body(new Word.Paragraph()));
        }

        var result = await service.ApplyAsync(
            new MemoryStream(source.ToArray()),
            "notes.docx",
            "buyer@example.com",
            CancellationToken.None);

        using var watermarked = WordprocessingDocument.Open(new MemoryStream(result.Content), false);
        var headerText = string.Join(
            " ",
            watermarked.MainDocumentPart!.HeaderParts
                .SelectMany(part => part.Header!.Descendants<Word.Text>())
                .Select(text => text.Text));
        Assert.Contains("buyer@example.com | notehubmu.com", headerText);
    }

    [Fact]
    public async Task PresentationAddsWatermarkToEverySlide()
    {
        using var source = new MemoryStream();
        using (var document = PresentationDocument.Create(
            source,
            DocumentFormat.OpenXml.PresentationDocumentType.Presentation,
            true))
        {
            var presentationPart = document.AddPresentationPart();
            presentationPart.Presentation = new Presentation.Presentation();
            var slideIdList = new Presentation.SlideIdList();
            for (uint index = 0; index < 2; index++)
            {
                var slidePart = presentationPart.AddNewPart<SlidePart>();
                slidePart.Slide = new Presentation.Slide(
                    new Presentation.CommonSlideData(
                        new Presentation.ShapeTree(
                            new Presentation.NonVisualGroupShapeProperties(
                                new Presentation.NonVisualDrawingProperties { Id = 1, Name = "" },
                                new Presentation.NonVisualGroupShapeDrawingProperties(),
                                new Presentation.ApplicationNonVisualDrawingProperties()),
                            new Presentation.GroupShapeProperties())));
                slidePart.Slide.Save();
                slideIdList.Append(new Presentation.SlideId
                {
                    Id = 256 + index,
                    RelationshipId = presentationPart.GetIdOfPart(slidePart)
                });
            }
            presentationPart.Presentation.Append(slideIdList);
            presentationPart.Presentation.Save();
        }

        var result = await service.ApplyAsync(
            new MemoryStream(source.ToArray()),
            "notes.pptx",
            "buyer@example.com",
            CancellationToken.None);

        using var watermarked = PresentationDocument.Open(new MemoryStream(result.Content), false);
        var slideText = watermarked.PresentationPart!.SlideParts
            .SelectMany(part => part.Slide!.Descendants<DocumentFormat.OpenXml.Drawing.Text>())
            .Select(text => text.Text)
            .ToList();
        Assert.Equal(2, slideText.Count);
        Assert.All(slideText, text => Assert.Equal("buyer@example.com | notehubmu.com", text));
    }

    [Fact]
    public async Task SpreadsheetAddsWatermarkToEverySheet()
    {
        using var source = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(
            source,
            DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook,
            true))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Spreadsheet.Workbook();
            var sheets = workbookPart.Workbook.AppendChild(new Spreadsheet.Sheets());
            for (uint index = 0; index < 2; index++)
            {
                var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
                worksheetPart.Worksheet = new Spreadsheet.Worksheet(new Spreadsheet.SheetData());
                worksheetPart.Worksheet.Save();
                sheets.Append(new Spreadsheet.Sheet
                {
                    Id = workbookPart.GetIdOfPart(worksheetPart),
                    SheetId = index + 1,
                    Name = $"Sheet{index + 1}"
                });
            }
            workbookPart.Workbook.Save();
        }

        var result = await service.ApplyAsync(
            new MemoryStream(source.ToArray()),
            "notes.xlsx",
            "buyer@example.com",
            CancellationToken.None);

        using var watermarked = SpreadsheetDocument.Open(new MemoryStream(result.Content), false);
        var headers = watermarked.WorkbookPart!.WorksheetParts
            .Select(part => part.Worksheet!.GetFirstChild<Spreadsheet.HeaderFooter>()?.OddHeader?.Text)
            .ToList();
        Assert.Equal(2, headers.Count);
        Assert.All(headers, header => Assert.Equal("&Cbuyer@example.com | notehubmu.com", header));
    }

    [Theory]
    [InlineData(".doc")]
    [InlineData(".ppt")]
    [InlineData(".xls")]
    public async Task LegacyOfficeFilesRemainUnmodified(string extension)
    {
        var original = new byte[] { 1, 2, 3 };

        var result = await service.ApplyAsync(
            new MemoryStream(original),
            $"notes{extension}",
            "buyer@example.com",
            CancellationToken.None);

        Assert.Equal(original, result.Content);
    }
}

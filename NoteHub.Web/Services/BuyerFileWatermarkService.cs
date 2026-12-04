using DocumentFormat.OpenXml.Packaging;
using Spreadsheet = DocumentFormat.OpenXml.Spreadsheet;
using Word = DocumentFormat.OpenXml.Wordprocessing;
using OnePdf;
using SkiaSharp;
using ImageMagick;

namespace NoteHub.Web.Services;

public sealed record WatermarkedDownload(byte[] Content, string ContentType);

public sealed class BuyerFileWatermarkService
{
    public async Task<WatermarkedDownload> ApplyAsync(
        Stream source,
        string fileName,
        string buyerEmail,
        CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var mark = $"{buyerEmail} | notehubmu.com";
        await using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, cancellationToken);
        var original = buffer.ToArray();

        return extension switch
        {
            ".pdf" => new(WatermarkPdf(original, mark), "application/pdf"),
            ".gif" => new(WatermarkGif(original, mark), ContentTypeFor(extension)),
            ".png" or ".jpg" or ".jpeg" or ".webp" =>
                new(WatermarkImage(original, extension, mark), ContentTypeFor(extension)),
            ".docx" => new(WatermarkWordDocument(original, mark), ContentTypeFor(extension)),
            ".pptx" => new(WatermarkPresentation(original, mark), ContentTypeFor(extension)),
            ".xlsx" => new(WatermarkSpreadsheet(original, mark), ContentTypeFor(extension)),
            ".doc" or ".ppt" or ".xls" => new(original, ContentTypeFor(extension)),
            _ => throw new InvalidDataException($"Watermarking is not supported for '{extension}'.")
        };
    }

    private static byte[] WatermarkPdf(byte[] content, string watermark)
    {
        using var document = PdfDocument.Open(
            content,
            new PdfOpenOptions { AllowEditing = true });
        var font = document.AddStandardFont("Helvetica-Bold");
        document.AddTextStamp(
            watermark,
            font,
            12,
            new PdfStampOptions
            {
                Opacity = 0.18,
                RotationDegrees = 30
            });

        using var output = new MemoryStream();
        document.Save(output);
        return output.ToArray();
    }

    private static byte[] WatermarkImage(byte[] content, string extension, string watermark)
    {
        using var bitmap = SKBitmap.Decode(content)
            ?? throw new InvalidDataException("The selected image could not be decoded for watermarking.");
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint
        {
            Color = new SKColor(80, 80, 80, 120),
            IsAntialias = true
        };
        using var typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default;
        using var font = new SKFont(typeface, Math.Max(16, bitmap.Width / 28f));
        DrawWrappedWatermark(canvas, bitmap.Width, bitmap.Height, watermark, font, paint);

        var format = extension switch
        {
            ".jpg" or ".jpeg" => SKEncodedImageFormat.Jpeg,
            ".webp" => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Png
        };
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(format, 90)
            ?? throw new InvalidDataException($"The {extension} image format cannot be encoded with a watermark.");
        return encoded.ToArray();
    }

    private static byte[] WatermarkGif(byte[] content, string watermark)
    {
        using var frames = new MagickImageCollection(content);
        if (frames.Count == 0)
        {
            throw new InvalidDataException("The selected GIF contains no frames.");
        }

        frames.Coalesce();
        foreach (var frame in frames)
        {
            var overlayBytes = CreateWatermarkOverlayPng(
                watermark,
                checked((int)frame.Width),
                checked((int)frame.Height));
            using var overlay = new MagickImage(overlayBytes);
            frame.Composite(overlay, Gravity.Center, CompositeOperator.Over);
        }

        using var output = new MemoryStream();
        frames.Write(output, MagickFormat.Gif);
        return output.ToArray();
    }

    private static byte[] WatermarkWordDocument(byte[] content, string watermark)
    {
        using var stream = new MemoryStream();
        stream.Write(content);
        stream.Position = 0;
        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var mainPart = document.MainDocumentPart
                ?? throw new InvalidDataException("The Word document is missing its main document part.");
            var wordDocument = mainPart.Document
                ?? throw new InvalidDataException("The Word document has no document XML.");
            var body = wordDocument.Body
                ?? throw new InvalidDataException("The Word document has no body.");
            var sections = body.Elements<Word.SectionProperties>().ToList();
            if (sections.Count == 0)
            {
                var section = new Word.SectionProperties();
                body.Append(section);
                sections.Add(section);
            }

            var watermarkedHeaders = new HashSet<HeaderPart>();
            foreach (var section in sections)
            {
                foreach (var type in new[]
                {
                    Word.HeaderFooterValues.Default,
                    Word.HeaderFooterValues.First,
                    Word.HeaderFooterValues.Even
                })
                {
                    var references = section.Elements<Word.HeaderReference>()
                        .Where(reference => reference.Type?.Value == type)
                        .ToList();
                    if (references.Count == 0)
                    {
                        var headerPart = mainPart.AddNewPart<HeaderPart>();
                        SetHeaderContent(headerPart, watermark);
                        section.PrependChild(new Word.HeaderReference
                        {
                            Type = type,
                            Id = mainPart.GetIdOfPart(headerPart)
                        });
                        watermarkedHeaders.Add(headerPart);
                        continue;
                    }

                    foreach (var reference in references)
                    {
                        var relationshipId = reference.Id?.Value
                            ?? throw new InvalidDataException("A Word header reference has no relationship ID.");
                        var headerPart = mainPart.GetPartById(relationshipId) as HeaderPart
                            ?? throw new InvalidDataException("A Word header reference is invalid.");
                        if (watermarkedHeaders.Add(headerPart))
                        {
                            SetHeaderContent(headerPart, watermark);
                        }
                    }
                }
            }
            wordDocument.Save();
        }

        return stream.ToArray();
    }

    private static byte[] CreateWatermarkOverlayPng(string watermark, int width, int height)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = new SKColor(80, 80, 80, 145), IsAntialias = true };
        using var typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default;
        using var font = new SKFont(typeface, Math.Max(8, Math.Min(width, height) / 12f));
        DrawWrappedWatermark(canvas, width, height, watermark, font, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidDataException("The buyer watermark overlay could not be encoded.");
        return encoded.ToArray();
    }

    private static void DrawWrappedWatermark(
        SKCanvas canvas,
        int width,
        int height,
        string watermark,
        SKFont font,
        SKPaint paint)
    {
        var lines = WrapWatermark(watermark, width, font, paint);
        var maxFontSize = Math.Max(1, (height - 8f) / (lines.Count * 1.2f));
        if (font.Size > maxFontSize)
        {
            using var smallerFont = new SKFont(font.Typeface, maxFontSize);
            lines = WrapWatermark(watermark, width, smallerFont, paint);
            DrawWatermarkLines(canvas, width, height, lines, smallerFont, paint);
            return;
        }

        DrawWatermarkLines(canvas, width, height, lines, font, paint);
    }

    private static List<string> WrapWatermark(string watermark, int width, SKFont font, SKPaint paint)
    {
        var maxLineWidth = Math.Max(1, width - 32);
        var lines = new List<string>();
        var current = "";
        foreach (var character in watermark)
        {
            var candidate = current + character;
            if (current.Length > 0 && font.MeasureText(candidate, paint) > maxLineWidth)
            {
                lines.Add(current);
                current = character.ToString();
            }
            else
            {
                current = candidate;
            }
        }
        if (current.Length > 0)
        {
            lines.Add(current);
        }
        return lines;
    }

    private static void DrawWatermarkLines(
        SKCanvas canvas,
        int width,
        int height,
        IReadOnlyList<string> lines,
        SKFont font,
        SKPaint paint)
    {
        var lineHeight = font.Size * 1.2f;
        var firstBaseline = (height - lines.Count * lineHeight) / 2f + font.Size;
        for (var index = 0; index < lines.Count; index++)
        {
            canvas.DrawText(
                lines[index],
                width / 2f,
                firstBaseline + index * lineHeight,
                SKTextAlign.Center,
                font,
                paint);
        }
    }

    private static void SetHeaderContent(HeaderPart headerPart, string watermark)
    {
        var header = headerPart.Header ?? new Word.Header();
        header.Append(
            new Word.Paragraph(
                new Word.ParagraphProperties(new Word.Justification { Val = Word.JustificationValues.Center }),
                new Word.Run(
                    new Word.RunProperties(new Word.Bold()),
                    new Word.Text(watermark))));
        headerPart.Header = header;
        header.Save();
    }

    private static byte[] WatermarkPresentation(byte[] content, string watermark)
    {
        using var stream = new MemoryStream();
        stream.Write(content);
        stream.Position = 0;
        using (var presentation = PresentationDocument.Open(stream, true))
        {
            foreach (var slidePart in presentation.PresentationPart?.SlideParts
                ?? throw new InvalidDataException("The PowerPoint file has no presentation part."))
            {
                var slide = slidePart.Slide
                    ?? throw new InvalidDataException("The PowerPoint file contains an empty slide.");
                var shapeTree = slide.CommonSlideData?.ShapeTree
                    ?? throw new InvalidDataException("The PowerPoint slide is missing its shape tree.");
                var id = shapeTree.Elements<DocumentFormat.OpenXml.Presentation.Shape>()
                    .Select(shape => shape.NonVisualShapeProperties?.NonVisualDrawingProperties?.Id?.Value ?? 0u)
                    .DefaultIfEmpty(1u)
                    .Max();
                var shape = new DocumentFormat.OpenXml.Presentation.Shape(
                    new DocumentFormat.OpenXml.Presentation.NonVisualShapeProperties(
                        new DocumentFormat.OpenXml.Presentation.NonVisualDrawingProperties
                        {
                            Id = id + 1,
                            Name = "NoteHub buyer watermark"
                        },
                        new DocumentFormat.OpenXml.Presentation.NonVisualShapeDrawingProperties(),
                        new DocumentFormat.OpenXml.Presentation.ApplicationNonVisualDrawingProperties()),
                    new DocumentFormat.OpenXml.Presentation.ShapeProperties(
                        new DocumentFormat.OpenXml.Drawing.Transform2D(
                            new DocumentFormat.OpenXml.Drawing.Offset { X = 1000000, Y = 3300000 },
                            new DocumentFormat.OpenXml.Drawing.Extents { Cx = 8000000, Cy = 700000 }),
                        new DocumentFormat.OpenXml.Drawing.PresetGeometry(
                            new DocumentFormat.OpenXml.Drawing.AdjustValueList())
                        {
                            Preset = DocumentFormat.OpenXml.Drawing.ShapeTypeValues.Rectangle
                        },
                        new DocumentFormat.OpenXml.Drawing.NoFill(),
                        new DocumentFormat.OpenXml.Drawing.Outline(new DocumentFormat.OpenXml.Drawing.NoFill())),
                    new DocumentFormat.OpenXml.Presentation.TextBody(
                        new DocumentFormat.OpenXml.Drawing.BodyProperties(),
                        new DocumentFormat.OpenXml.Drawing.ListStyle(),
                        new DocumentFormat.OpenXml.Drawing.Paragraph(
                            new DocumentFormat.OpenXml.Drawing.Run(
                                new DocumentFormat.OpenXml.Drawing.RunProperties
                                {
                                    FontSize = 1800,
                                    Bold = true,
                                    Italic = true
                                },
                                new DocumentFormat.OpenXml.Drawing.Text(watermark)),
                            new DocumentFormat.OpenXml.Drawing.EndParagraphRunProperties())));
                shapeTree.Append(shape);
                slide.Save();
            }
        }

        return stream.ToArray();
    }

    private static byte[] WatermarkSpreadsheet(byte[] content, string watermark)
    {
        using var stream = new MemoryStream();
        stream.Write(content);
        stream.Position = 0;
        using (var spreadsheet = SpreadsheetDocument.Open(stream, true))
        {
            var workbookPart = spreadsheet.WorkbookPart
                ?? throw new InvalidDataException("The Excel file has no workbook part.");
            foreach (var sheet in workbookPart.WorksheetParts)
            {
                var worksheet = sheet.Worksheet
                    ?? throw new InvalidDataException("The Excel file contains a worksheet with no XML content.");
                var headerFooter = worksheet.GetFirstChild<Spreadsheet.HeaderFooter>();
                if (headerFooter is null)
                {
                    headerFooter = new Spreadsheet.HeaderFooter();
                    worksheet.Append(headerFooter);
                }
                var headerText = watermark.Replace("&", "&&", StringComparison.Ordinal);
                headerFooter.OddHeader = new Spreadsheet.OddHeader($"&C{headerText}");
                worksheet.Save();
            }
        }

        return stream.ToArray();
    }

    private static string ContentTypeFor(string extension) => extension switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".doc" => "application/msword",
        ".ppt" => "application/vnd.ms-powerpoint",
        ".xls" => "application/vnd.ms-excel",
        _ => "application/octet-stream"
    };
}

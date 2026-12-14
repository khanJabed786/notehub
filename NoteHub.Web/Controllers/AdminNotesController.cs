using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.ViewModels;
using NoteHub.Web.Services;
using System.Text.RegularExpressions;

namespace NoteHub.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Notes")]
public sealed class AdminNotesController(
    NoteHubDbContext db,
    IAuditLogService auditLogs,
    IPdfStorageService pdfStorage,
    SubjectResolutionService subjectResolver,
    IWebHostEnvironment environment,
    NoteFileUploadProcessor fileProcessor) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? state, int page = 1, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        const int pageSize = 20;
        var notes = db.Notes.AsNoTracking()
            .Include(x => x.Branch)
            .Include(x => x.Semester)
            .Include(x => x.Subject)
            .Include(x => x.Attachments)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            notes = notes.Where(x => EF.Functions.ILike(x.Title, $"%{term}%"));
        }
        notes = state switch
        {
            "pending" => notes.Where(x => !x.IsVerified),
            "verified" => notes.Where(x => x.IsVerified && !x.IsPublished),
            "published" => notes.Where(x => x.IsVerified && x.IsPublished),
            _ => notes
        };

        var total = await notes.CountAsync(cancellationToken);
        var items = await notes.OrderBy(x => x.IsVerified).ThenByDescending(x => x.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        ViewBag.Query = q;
        ViewBag.State = state;
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.Total = total;
        ViewBag.TotalPages = (int)Math.Ceiling(total / (double)pageSize);
        ViewData["Title"] = "Notes Verification";
        return View(items);
    }

    [HttpGet("{id:guid}/Preview")]
    public async Task<IActionResult> Preview(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null || string.IsNullOrWhiteSpace(note.PrivatePdfPath))
        {
            return NotFound();
        }
        if (!await pdfStorage.ExistsAsync(note.PrivatePdfPath, cancellationToken))
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Content-Disposition"] = "inline";
        return File(await pdfStorage.OpenReadAsync(note.PrivatePdfPath, cancellationToken), "application/pdf");
    }

    [HttpGet("{id:guid}/Files/{attachmentId:guid}")]
    public async Task<IActionResult> PreviewAttachment(
        Guid id,
        Guid attachmentId,
        bool download = false,
        CancellationToken cancellationToken = default)
    {
        var attachment = await db.NoteAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == attachmentId && x.NoteId == id, cancellationToken);
        if (attachment is null || !await pdfStorage.ExistsAsync(attachment.StoredPath, cancellationToken))
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (download || !UploadFileFormatValidator.IsInlinePreviewAllowed(attachment.ContentType))
        {
            return File(
                await pdfStorage.OpenReadAsync(attachment.StoredPath, cancellationToken),
                attachment.ContentType,
                attachment.OriginalFileName);
        }
        Response.Headers["Content-Disposition"] = "inline";
        return File(await pdfStorage.OpenReadAsync(attachment.StoredPath, cancellationToken), attachment.ContentType);
    }

    [HttpPost("{id:guid}/Verify")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(Guid id, bool publish, CancellationToken cancellationToken)
    {
        var note = await db.Notes.Include(x => x.Attachments)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }
        var hasFiles = note.Attachments.Count > 0 || !string.IsNullOrWhiteSpace(note.PrivatePdfPath);
        if (!hasFiles)
        {
            TempData["ErrorMessage"] = "Cannot verify: this note has no uploaded files.";
            return RedirectToAction(nameof(Index));
        }
        foreach (var attachment in note.Attachments)
        {
            if (!await pdfStorage.ExistsAsync(attachment.StoredPath, cancellationToken))
            {
                TempData["ErrorMessage"] = $"Cannot verify: {attachment.OriginalFileName} is missing from storage.";
                return RedirectToAction(nameof(Index));
            }
        }
        if (note.Attachments.Count == 0 &&
            !string.IsNullOrWhiteSpace(note.PrivatePdfPath) &&
            !await pdfStorage.ExistsAsync(note.PrivatePdfPath, cancellationToken))
        {
            TempData["ErrorMessage"] = "Cannot verify: the private PDF file is missing.";
            return RedirectToAction(nameof(Index));
        }

        note.IsVerified = true;
        note.IsPublished = publish;
        note.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync(
            publish ? "NoteVerifiedAndPublished" : "NoteVerified",
            User.Identity?.Name,
            "Note",
            id.ToString(),
            note.Title,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = publish ? "Note verified and published." : "Note verified and kept unpublished.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/Publish")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Notes.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }
        if (!note.IsVerified)
        {
            TempData["ErrorMessage"] = "Verify the note before publishing.";
            return RedirectToAction(nameof(Index));
        }

        note.IsPublished = true;
        note.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("NotePublished", User.Identity?.Name, "Note", id.ToString(), note.Title,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Note published.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:guid}/Unpublish")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unpublish(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Notes.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }
        note.IsPublished = false;
        note.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("NoteUnpublished", User.Identity?.Name, "Note", id.ToString(), note.Title,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Note unpublished.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:guid}/Edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Notes.AsNoTracking().Include(x => x.Attachments)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }

        var model = new AdminNoteEditViewModel
        {
            Title = note.Title,
            Description = note.Description,
            BranchId = note.BranchId,
            SemesterId = note.SemesterId,
            SubjectName = (await db.Subjects.AsNoTracking()
                .Where(x => x.Id == note.SubjectId)
                .Select(x => x.Name)
                .FirstAsync(cancellationToken)),
            DownloadPrice = note.DownloadPrice,
            SolutionPrice = note.SolutionPrice,
            SolutionVideoUrl = note.SolutionVideoUrl,
            IsDownloadable = note.IsDownloadable,
            IsVerified = note.IsVerified,
            IsPublished = note.IsPublished,
            IsPreviousYearQuestion = note.IsPreviousYearQuestion,
            ExamName = note.ExamName,
            ExamYear = note.ExamYear,
            UpiId = note.UpiId,
            CurrentUpiQrImagePath = note.UpiQrImagePath,
            CurrentAttachments = note.Attachments.OrderBy(x => x.SortOrder).ToList()
        };
        await LoadEditOptionsAsync(model, cancellationToken);
        ViewData["Title"] = "Edit note";
        ViewBag.NoteId = note.Id;
        return View(model);
    }

    [HttpPost("{id:guid}/Edit")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(90 * 1024 * 1024)]
    public async Task<IActionResult> Edit(Guid id, AdminNoteEditViewModel model, CancellationToken cancellationToken)
    {
        var note = await db.Notes.Include(x => x.Attachments)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }

        if (model.IsPublished && !model.IsVerified)
        {
            ModelState.AddModelError(nameof(model.IsVerified), "A note must be verified before it can be published.");
        }
        if (!model.IsPreviousYearQuestion &&
            (!model.RemoveSolution && note.Attachments.Any(x => x.IsSolution)))
        {
            ModelState.AddModelError(nameof(model.IsPreviousYearQuestion),
                "Remove the solution file before changing this PYQ to a regular note.");
        }
        var existingSolutionAvailable = note.Attachments.Any(x => x.IsSolution) && !model.RemoveSolution;
        if (model.IsPreviousYearQuestion && model.SolutionPrice > 0 &&
            !existingSolutionAvailable && model.SolutionFile is not { Length: > 0 })
        {
            ModelState.AddModelError(nameof(model.SolutionPrice),
                "A solution PDF is required before setting a solution price.");
        }
        model.UpiId = model.UpiId?.Trim();
        if (!string.IsNullOrWhiteSpace(model.UpiId) &&
            !Regex.IsMatch(model.UpiId, @"^[A-Za-z0-9._-]{2,100}@[A-Za-z0-9.-]{2,50}$"))
        {
            ModelState.AddModelError(nameof(model.UpiId), "Enter a valid UPI ID such as name@bank.");
        }

        if (ModelState.IsValid)
        {
            var resolvedSubject = await subjectResolver.ResolveAsync(
                model.BranchId, model.SemesterId, model.SubjectName, cancellationToken);
            if (resolvedSubject.Subject is null)
            {
                ModelState.AddModelError(nameof(model.SubjectName), resolvedSubject.Error!);
            }
            else
            {
                var previousPdfPath = note.PrivatePdfPath;
                var previousPdfHash = note.Sha256;
                var previousQrPath = note.UpiQrImagePath;
                string? newQrPath = null;
                PreparedNoteFilesResult? preparedFiles = null;
                PreparedNoteFilesResult? preparedSolutionFiles = null;
                var uploads = model.Files.Where(x => x.Length > 0).ToList();
                if (model.Pdf is not null)
                {
                    uploads.Add(model.Pdf);
                }
                if (model.UpiQrImage is not null)
                {
                    var qrResult = await SavePaymentQrAsync(model.UpiQrImage, cancellationToken);
                    if (qrResult.Error is not null)
                    {
                        ModelState.AddModelError(nameof(model.UpiQrImage), qrResult.Error);
                    }
                    else
                    {
                        newQrPath = qrResult.Path;
                    }
                }
                if (uploads.Count > 0)
                {
                    if (!pdfStorage.IsCloudinaryConfigured ||
                        !await pdfStorage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken))
                    {
                        ModelState.AddModelError(nameof(model.Files), "Admin uploads are paused because Cloudinary is not configured or has been disabled in the admin dashboard.");
                    }
                    else
                    {
                        preparedFiles = await fileProcessor.ProcessAsync(
                            uploads,
                            false,
                            cancellationToken,
                            FileStorageTarget.AdminCloudinary);
                    }
                    if (preparedFiles is not null && !preparedFiles.IsValid)
                    {
                        ModelState.AddModelError(nameof(model.Files), preparedFiles.Error ?? "File validation failed.");
                    }
                }
                if (model.SolutionFile is { Length: > 0 })
                {
                    if (!pdfStorage.IsCloudinaryConfigured ||
                        !await pdfStorage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken))
                    {
                        ModelState.AddModelError(nameof(model.SolutionFile),
                            "Admin uploads are paused because Cloudinary is not configured or has been disabled in the admin dashboard.");
                    }
                    else
                    {
                        try
                        {
                            preparedSolutionFiles = await fileProcessor.ProcessAsync(
                                [model.SolutionFile],
                                false,
                                cancellationToken,
                                FileStorageTarget.AdminCloudinary);
                        }
                        catch
                        {
                            if (preparedFiles is { IsValid: true })
                            {
                                await fileProcessor.DeletePreparedFilesAsync(preparedFiles.Files, CancellationToken.None);
                            }
                            if (newQrPath is not null)
                            {
                                DeletePaymentQr(newQrPath);
                            }
                            throw;
                        }
                    }
                    if (preparedSolutionFiles is not null &&
                        (!preparedSolutionFiles.IsValid ||
                         preparedSolutionFiles.Files.Any(x =>
                             !string.Equals(x.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase))))
                    {
                        ModelState.AddModelError(nameof(model.SolutionFile),
                            preparedSolutionFiles.Error ?? "The solution must be a valid PDF.");
                    }
                }

                if (ModelState.IsValid)
                {
                    var oldSolutionPaths = note.Attachments
                        .Where(x => x.IsSolution && (model.RemoveSolution || preparedSolutionFiles is not null))
                        .Select(x => x.StoredPath)
                        .ToList();
                    if (model.RemoveSolution || preparedSolutionFiles is not null)
                    {
                        foreach (var oldSolution in note.Attachments.Where(x => x.IsSolution).ToList())
                        {
                            note.Attachments.Remove(oldSolution);
                            db.NoteAttachments.Remove(oldSolution);
                        }
                    }
                    var newPrimaryPdf = preparedFiles?.Files.FirstOrDefault(x => x.IsPrimaryPdf);
                    if (newPrimaryPdf is not null)
                    {
                        foreach (var oldPrimary in note.Attachments.Where(x => x.IsPrimaryPdf).ToList())
                        {
                            note.Attachments.Remove(oldPrimary);
                            db.NoteAttachments.Remove(oldPrimary);
                        }
                        note.PrivatePdfPath = newPrimaryPdf.StoredPath;
                        note.Sha256 = newPrimaryPdf.Sha256;
                        note.PdfSizeBytes = newPrimaryPdf.SizeBytes;
                    }
                    if (preparedFiles is not null)
                    {
                        foreach (var file in preparedFiles.Files)
                        {
                            note.Attachments.Add(new NoteAttachment
                            {
                                Id = Guid.NewGuid(),
                                OriginalFileName = file.OriginalFileName,
                                ContentType = file.ContentType,
                                StoredPath = file.StoredPath,
                                Sha256 = file.Sha256,
                                SizeBytes = file.SizeBytes,
                                UploadedByUserId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
                                SortOrder = note.Attachments.Count,
                                IsPrimaryPdf = file.IsPrimaryPdf
                            });
                        }
                    }
                    if (preparedSolutionFiles is { IsValid: true })
                    {
                        foreach (var file in preparedSolutionFiles.Files)
                        {
                            note.Attachments.Add(new NoteAttachment
                            {
                                Id = Guid.NewGuid(),
                                OriginalFileName = file.OriginalFileName,
                                ContentType = file.ContentType,
                                StoredPath = file.StoredPath,
                                Sha256 = file.Sha256,
                                SizeBytes = file.SizeBytes,
                                UploadedByUserId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
                                SortOrder = note.Attachments.Count,
                                IsSolution = true
                            });
                        }
                    }
                    note.Title = model.Title.Trim();
                    note.Description = model.Description?.Trim();
                    note.BranchId = model.BranchId;
                    note.SemesterId = model.SemesterId;
                    note.SubjectId = resolvedSubject.Subject.Id;
                    note.DownloadPrice = model.DownloadPrice;
                    note.SolutionPrice = model.IsPreviousYearQuestion ? model.SolutionPrice : 0m;
                    note.SolutionVideoUrl = model.IsPreviousYearQuestion
                        ? model.SolutionVideoUrl?.Trim()
                        : null;
                    note.IsDownloadable = model.IsDownloadable;
                    note.IsVerified = model.IsVerified;
                    note.IsPublished = model.IsPublished;
                    note.IsPreviousYearQuestion = model.IsPreviousYearQuestion;
                    note.ExamName = model.IsPreviousYearQuestion ? model.ExamName?.Trim() : null;
                    note.ExamYear = model.IsPreviousYearQuestion ? model.ExamYear : null;
                    note.UpiId = string.IsNullOrWhiteSpace(model.UpiId) ? null : model.UpiId;
                    if (model.RemoveUpiQrImage)
                    {
                        note.UpiQrImagePath = null;
                    }
                    else if (newQrPath is not null)
                    {
                        note.UpiQrImagePath = newQrPath;
                    }
                    note.UpdatedAtUtc = DateTime.UtcNow;
                    try
                    {
                        await db.SaveChangesAsync(cancellationToken);
                    }
                    catch (DbUpdateException)
                    {
                        if (preparedFiles is { IsValid: true })
                        {
                            await fileProcessor.DeletePreparedFilesAsync(preparedFiles.Files, CancellationToken.None);
                        }
                        if (preparedSolutionFiles is { IsValid: true })
                        {
                            await fileProcessor.DeletePreparedFilesAsync(preparedSolutionFiles.Files, CancellationToken.None);
                        }
                        if (newQrPath is not null)
                        {
                            DeletePaymentQr(newQrPath);
                        }
                        throw;
                    }

                    if ((model.RemoveUpiQrImage || newQrPath is not null) && previousQrPath is not null)
                    {
                        DeletePaymentQr(previousQrPath);
                    }
                    foreach (var oldSolutionPath in oldSolutionPaths)
                    {
                        await pdfStorage.DeleteAsync(oldSolutionPath, cancellationToken);
                    }
                    if (preparedFiles?.Files.Any(x => x.IsPrimaryPdf) == true &&
                        previousPdfPath is not null && previousPdfHash != note.Sha256)
                    {
                        await pdfStorage.DeleteAsync(previousPdfPath, cancellationToken);
                    }
                    await auditLogs.WriteAsync("NoteUpdated", User.Identity?.Name, "Note", note.Id.ToString(), note.Title,
                        HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
                    TempData["StatusMessage"] = "Note updated.";
                    return RedirectToAction(nameof(Index));
                }
                if (preparedFiles is { IsValid: true })
                {
                    await fileProcessor.DeletePreparedFilesAsync(preparedFiles.Files, CancellationToken.None);
                }
                if (preparedSolutionFiles is { IsValid: true })
                {
                    await fileProcessor.DeletePreparedFilesAsync(preparedSolutionFiles.Files, CancellationToken.None);
                }
                if (newQrPath is not null)
                {
                    DeletePaymentQr(newQrPath);
                }
            }
        }

        await LoadEditOptionsAsync(model, cancellationToken);
        ViewData["Title"] = "Edit note";
        ViewBag.NoteId = id;
        model.CurrentUpiQrImagePath = await db.Notes.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.UpiQrImagePath)
            .FirstOrDefaultAsync(cancellationToken);
        model.CurrentAttachments = await db.NoteAttachments.AsNoTracking()
            .Where(x => x.NoteId == id)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);
        return View(model);
    }

    [HttpPost("{id:guid}/Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Notes.Include(x => x.Attachments)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }
        var hasDirectPurchaseHistory = await db.Purchases.AnyAsync(x => x.NoteId == id, cancellationToken);
        var hasPackagePurchaseHistory = await db.PackageNotes.AnyAsync(
            x => x.NoteId == id && db.Purchases.Any(purchase => purchase.PackageId == x.PackageId),
            cancellationToken);
        if (hasDirectPurchaseHistory || hasPackagePurchaseHistory)
        {
            TempData["ErrorMessage"] = "This note is part of purchase history and cannot be permanently deleted. Unpublish it instead.";
            return RedirectToAction(nameof(Index));
        }

        var storedPaths = note.Attachments.Select(x => x.StoredPath)
            .Append(note.PrivatePdfPath)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        db.Notes.Remove(note);
        await db.SaveChangesAsync(cancellationToken);
        foreach (var storedPath in storedPaths)
        {
            await pdfStorage.DeleteAsync(storedPath!, cancellationToken);
        }
        if (!string.IsNullOrWhiteSpace(note.UpiQrImagePath))
        {
            DeletePaymentQr(note.UpiQrImagePath);
        }
        await auditLogs.WriteAsync("NoteDeleted", User.Identity?.Name, "Note", id.ToString(), note.Title,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Note deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadEditOptionsAsync(AdminNoteEditViewModel model, CancellationToken cancellationToken)
    {
        ViewBag.CloudinaryConfigured = pdfStorage.IsCloudinaryConfigured;
        ViewBag.CloudinaryUploadEnabled = await pdfStorage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken);
        model.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
        model.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
    }

    private async Task<(string? Path, string? Error)> SavePaymentQrAsync(IFormFile image, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(image.FileName).ToLowerInvariant();
        if (image.Length is <= 0 or > 4 * 1024 * 1024 ||
            extension is not (".png" or ".jpg" or ".jpeg" or ".webp"))
        {
            return (null, "Upload a PNG, JPG, or WebP QR image smaller than 4 MB.");
        }

        await using var memory = new MemoryStream();
        await image.CopyToAsync(memory, cancellationToken);
        var content = memory.ToArray();
        var validImage =
            (extension == ".png" && content.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) ||
            (extension is ".jpg" or ".jpeg" && content.Length >= 3 && content[0] == 255 && content[1] == 216 && content[2] == 255) ||
            (extension == ".webp" && content.Length >= 12 &&
                content.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                content.AsSpan(8, 4).SequenceEqual("WEBP"u8));
        if (!validImage)
        {
            return (null, "The uploaded file does not match its image format.");
        }

        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var directory = Path.Combine(webRoot, "payment-qr");
        Directory.CreateDirectory(directory);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await System.IO.File.WriteAllBytesAsync(Path.Combine(directory, fileName), content, cancellationToken);
        return ($"/payment-qr/{fileName}", null);
    }

    private void DeletePaymentQr(string path)
    {
        if (!path.StartsWith("/payment-qr/", StringComparison.Ordinal))
        {
            return;
        }
        var fileName = Path.GetFileName(path);
        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var fullPath = Path.Combine(webRoot, "payment-qr", fileName);
        if (System.IO.File.Exists(fullPath))
        {
            System.IO.File.Delete(fullPath);
        }
    }
}

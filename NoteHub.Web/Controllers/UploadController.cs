using System.Security.Cryptography;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.ViewModels;
using NoteHub.Web.Services;

namespace NoteHub.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin")]
public sealed class UploadController(
    NoteHubDbContext db,
    IPdfStorageService storage,
    IAuditLogService auditLogs,
    SubjectResolutionService subjectResolver,
    NoteFileUploadProcessor fileProcessor) : Controller
{
    [HttpGet("Upload")]
    public async Task<IActionResult> Upload(CancellationToken cancellationToken)
    {
        ViewBag.IsPyqUpload = false;
        ViewData["Title"] = "Upload notes";
        await LoadUploadOptionsAsync(cancellationToken);
        return View(new AdminUploadViewModel());
    }

    [HttpGet("PyqUpload")]
    public async Task<IActionResult> PyqUpload(CancellationToken cancellationToken)
    {
        ViewBag.IsPyqUpload = true;
        ViewData["Title"] = "Upload PYQ";
        await LoadUploadOptionsAsync(cancellationToken, true);
        return View("Upload", new AdminUploadViewModel());
    }

    [HttpPost("Upload")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(90 * 1024 * 1024)]
    public Task<IActionResult> Upload(AdminUploadViewModel model, CancellationToken cancellationToken) =>
        UploadCoreAsync(model, false, cancellationToken);

    [HttpPost("PyqUpload")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(90 * 1024 * 1024)]
    public Task<IActionResult> PyqUpload(AdminUploadViewModel model, CancellationToken cancellationToken) =>
        UploadCoreAsync(model, true, cancellationToken);

    private async Task<IActionResult> UploadCoreAsync(
        AdminUploadViewModel model,
        bool isPyqUpload,
        CancellationToken cancellationToken)
    {
        model.IsPreviousYearQuestion = isPyqUpload;
        if (!isPyqUpload)
        {
            model.ExamName = null;
            model.ExamYear = null;
            model.SolutionFile = null;
            model.SolutionPrice = 0;
            model.SolutionVideoUrl = null;
        }
        ViewBag.IsPyqUpload = isPyqUpload;
        ViewBag.CloudinaryConfigured = storage.IsCloudinaryConfigured;
        ViewBag.CloudinaryUploadEnabled = await storage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken);
        ViewData["Title"] = isPyqUpload ? "Upload PYQ" : "Upload notes";
        AddValidationErrors(PreviousYearQuestionMetadataValidation.Validate(
            isPyqUpload, model.ExamName, model.ExamYear, model.SolutionFile));
        if (isPyqUpload)
        {
            AddValidationErrors(YouTubeVideoUrlValidation.Validate(model.SolutionVideoUrl));
            AddValidationErrors(SolutionPriceValidation.Validate(model.SolutionPrice, model.SolutionFile));
        }
        if (!storage.IsCloudinaryConfigured || !await storage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken))
        {
            ModelState.AddModelError(nameof(model.Files), "Admin uploads are paused because Cloudinary is not configured or has been disabled in the admin dashboard.");
        }
        if (model.Files.Count == 0)
        {
            ModelState.AddModelError(nameof(model.Files), "Choose at least one PDF, image, or Office document.");
        }
        if (!ModelState.IsValid)
        {
            await LoadUploadOptionsAsync(cancellationToken, isPyqUpload);
            return View("Upload", model);
        }

        var resolvedSubject = await subjectResolver.ResolveAsync(
            model.BranchId, model.SemesterId, model.SubjectName, cancellationToken);
        if (resolvedSubject.Subject is null)
        {
            ModelState.AddModelError(nameof(model.SubjectName), resolvedSubject.Error!);
            await LoadUploadOptionsAsync(cancellationToken, isPyqUpload);
            return View("Upload", model);
        }

        var files = await fileProcessor.ProcessAsync(
            model.Files,
            false,
            cancellationToken,
            FileStorageTarget.AdminCloudinary);
        if (!files.IsValid)
        {
            if (resolvedSubject.IsNew)
            {
                db.Subjects.Remove(resolvedSubject.Subject);
            }
            ModelState.AddModelError(nameof(model.Files), files.Error ?? "File validation failed.");
            await LoadUploadOptionsAsync(cancellationToken, isPyqUpload);
            return View("Upload", model);
        }

        PreparedNoteFilesResult? solutionFiles = null;
        if (model.SolutionFile is { Length: > 0 })
        {
            try
            {
                solutionFiles = await fileProcessor.ProcessAsync(
                    [model.SolutionFile],
                    false,
                    cancellationToken,
                    FileStorageTarget.AdminCloudinary);
            }
            catch
            {
                await fileProcessor.DeletePreparedFilesAsync(files.Files, CancellationToken.None);
                throw;
            }
            if (!solutionFiles.IsValid ||
                solutionFiles.Files.Any(x => !string.Equals(x.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase)))
            {
                await fileProcessor.DeletePreparedFilesAsync(files.Files, CancellationToken.None);
                if (solutionFiles.IsValid)
                {
                    await fileProcessor.DeletePreparedFilesAsync(solutionFiles.Files, CancellationToken.None);
                }
                ModelState.AddModelError(nameof(model.SolutionFile),
                    solutionFiles.Error ?? "The solution must be a valid PDF.");
                await LoadUploadOptionsAsync(cancellationToken, isPyqUpload);
                return View("Upload", model);
            }
        }

        var primaryPdf = files.Files.FirstOrDefault(x => x.IsPrimaryPdf);
        var now = DateTime.UtcNow;
        var note = new Note
        {
            Id = Guid.NewGuid(),
            Title = model.Title.Trim(),
            Description = model.Description?.Trim(),
            BranchId = model.BranchId,
            SemesterId = model.SemesterId,
            SubjectId = resolvedSubject.Subject.Id,
            DownloadPrice = model.DownloadPrice,
            SolutionPrice = isPyqUpload ? model.SolutionPrice : 0m,
            SolutionVideoUrl = isPyqUpload ? model.SolutionVideoUrl?.Trim() : null,
            IsPublished = false,
            IsVerified = false,
            IsDownloadable = model.IsDownloadable,
            IsPreviousYearQuestion = isPyqUpload,
            ExamName = isPyqUpload ? model.ExamName?.Trim() : null,
            ExamYear = isPyqUpload ? model.ExamYear : null,
            PrivatePdfPath = primaryPdf?.StoredPath,
            Sha256 = primaryPdf?.Sha256,
            PdfSizeBytes = primaryPdf?.SizeBytes ?? 0,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        note.Attachments = files.Files.Select(file => new NoteAttachment
        {
            Id = Guid.NewGuid(),
            OriginalFileName = file.OriginalFileName,
            ContentType = file.ContentType,
            StoredPath = file.StoredPath,
            Sha256 = file.Sha256,
            SizeBytes = file.SizeBytes,
            UploadedByUserId = userManagerId(),
            SortOrder = file.SortOrder,
            IsPrimaryPdf = file.IsPrimaryPdf
        }).ToList();
        if (solutionFiles is { IsValid: true })
        {
            foreach (var file in solutionFiles.Files)
            {
                note.Attachments.Add(new NoteAttachment
                {
                    Id = Guid.NewGuid(),
                    OriginalFileName = file.OriginalFileName,
                    ContentType = file.ContentType,
                    StoredPath = file.StoredPath,
                    Sha256 = file.Sha256,
                    SizeBytes = file.SizeBytes,
                    UploadedByUserId = userManagerId(),
                    SortOrder = note.Attachments.Count,
                    IsSolution = true
                });
            }
        }
        db.Notes.Add(note);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await fileProcessor.DeletePreparedFilesAsync(files.Files, CancellationToken.None);
            if (solutionFiles is { IsValid: true })
            {
                await fileProcessor.DeletePreparedFilesAsync(solutionFiles.Files, CancellationToken.None);
            }
            throw;
        }
        await auditLogs.WriteAsync("NoteUploaded", User.Identity?.Name, "Note", note.Id.ToString(), note.Title,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Files uploaded to the verification queue. They are private until an administrator reviews them.";
        return Redirect("/Admin/Notes?state=pending");
    }

    [HttpGet("Submissions")]
    public async Task<IActionResult> Submissions(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Public Submissions";
        var items = await db.AnonymousSubmissions.AsNoTracking()
            .Include(x => x.Branch).Include(x => x.Semester).Include(x => x.Subject)
            .Include(x => x.Attachments)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);
        return View(items);
    }

    [HttpGet("Submissions/{id:guid}/Preview")]
    public async Task<IActionResult> PreviewSubmission(Guid id, CancellationToken cancellationToken)
    {
        var submission = await db.AnonymousSubmissions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (submission is null || string.IsNullOrWhiteSpace(submission.QuarantinePdfPath))
        {
            return NotFound();
        }
        if (!await storage.ExistsAsync(submission.QuarantinePdfPath, cancellationToken))
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Content-Disposition"] = "inline";
        return File(await storage.OpenReadAsync(submission.QuarantinePdfPath, cancellationToken), "application/pdf");
    }

    [HttpGet("Submissions/{id:guid}/Files/{attachmentId:guid}")]
    public async Task<IActionResult> OpenSubmissionFile(
        Guid id,
        Guid attachmentId,
        bool download = false,
        CancellationToken cancellationToken = default)
    {
        var attachment = await db.AnonymousSubmissionAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == attachmentId && x.SubmissionId == id, cancellationToken);
        if (attachment is null || !await storage.ExistsAsync(attachment.StoredPath, cancellationToken))
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (download || !UploadFileFormatValidator.IsInlinePreviewAllowed(attachment.ContentType))
        {
            return File(
                await storage.OpenReadAsync(attachment.StoredPath, cancellationToken),
                attachment.ContentType,
                attachment.OriginalFileName);
        }

        Response.Headers["Content-Disposition"] = "inline";
        return File(await storage.OpenReadAsync(attachment.StoredPath, cancellationToken), attachment.ContentType);
    }

    [HttpPost("Submissions/{id}/Approve")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveSubmission(Guid id, CancellationToken cancellationToken)
    {
        var submission = await db.AnonymousSubmissions
            .Include(x => x.Attachments)
            .FirstOrDefaultAsync(x => x.Id == id && x.Status == SubmissionStatus.Pending, cancellationToken);
        if (submission is null)
        {
            return NotFound();
        }
        var submittedFiles = submission.Attachments.OrderBy(x => x.SortOrder).ToList();
        if (submittedFiles.Count == 0 && !string.IsNullOrWhiteSpace(submission.QuarantinePdfPath))
        {
            submittedFiles.Add(new AnonymousSubmissionAttachment
            {
                Id = Guid.NewGuid(),
                SubmissionId = submission.Id,
                OriginalFileName = submission.OriginalFileName ?? "submission.pdf",
                ContentType = "application/pdf",
                StoredPath = submission.QuarantinePdfPath,
                Sha256 = submission.Sha256 ?? "",
                SizeBytes = submission.PdfSizeBytes,
                IsPrimaryPdf = true
            });
        }
        if (submittedFiles.Count == 0)
        {
            TempData["ErrorMessage"] = "Cannot approve: this submission has no files.";
            return RedirectToAction(nameof(Submissions));
        }
        foreach (var file in submittedFiles)
        {
            if (!await storage.ExistsAsync(file.StoredPath, cancellationToken))
            {
                TempData["ErrorMessage"] = $"Cannot approve: {file.OriginalFileName} is missing from storage.";
                return RedirectToAction(nameof(Submissions));
            }
        }

        var now = DateTime.UtcNow;
        var note = new Note
        {
            Id = Guid.NewGuid(),
            Title = submission.Title,
            Description = submission.Description,
            BranchId = submission.BranchId,
            SemesterId = submission.SemesterId,
            SubjectId = submission.SubjectId,
            DownloadPrice = 0m,
            IsPublished = true,
            IsVerified = true,
            IsDownloadable = true,
            PrivatePdfPath = submittedFiles.FirstOrDefault(x => x.IsPrimaryPdf)?.StoredPath,
            Sha256 = submittedFiles.FirstOrDefault(x => x.IsPrimaryPdf)?.Sha256,
            PdfSizeBytes = submittedFiles.FirstOrDefault(x => x.IsPrimaryPdf)?.SizeBytes ?? 0,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        note.Attachments = submittedFiles.Select(file => new NoteAttachment
        {
            Id = Guid.NewGuid(),
            OriginalFileName = file.OriginalFileName,
            ContentType = file.ContentType,
            StoredPath = file.StoredPath,
            Sha256 = file.Sha256,
            SizeBytes = file.SizeBytes,
            UploadedByUserId = userManagerId(),
            SortOrder = file.SortOrder,
            IsPrimaryPdf = file.IsPrimaryPdf
        }).ToList();
        db.Notes.Add(note);
        submission.Status = SubmissionStatus.Approved;
        submission.ReviewedAtUtc = now;
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("SubmissionApproved", User.Identity?.Name, "AnonymousSubmission", submission.Id.ToString(),
            submission.ReferenceNumber, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Submission approved and published.";
        return RedirectToAction(nameof(Submissions));
    }

    [HttpPost("Submissions/{id}/Reject")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectSubmission(Guid id, string? reason, CancellationToken cancellationToken)
    {
        var submission = await db.AnonymousSubmissions.FindAsync([id], cancellationToken);
        if (submission is null || submission.Status != SubmissionStatus.Pending)
        {
            return NotFound();
        }
        submission.Status = SubmissionStatus.Rejected;
        submission.RejectionReason = reason?.Trim();
        submission.ReviewedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("SubmissionRejected", User.Identity?.Name, "AnonymousSubmission", submission.Id.ToString(),
            submission.RejectionReason, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "Submission rejected.";
        return RedirectToAction(nameof(Submissions));
    }

    [HttpGet("BulkUpload")]
    public async Task<IActionResult> BulkUpload(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Bulk Upload";
        ViewBag.CloudinaryConfigured = storage.IsCloudinaryConfigured;
        ViewBag.CloudinaryUploadEnabled = await storage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken);
        return View(await LoadBulkUploadOptionsAsync(new BulkUploadViewModel(), cancellationToken));
    }

    [HttpPost("BulkUpload")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(110 * 1024 * 1024)]
    public async Task<IActionResult> BulkUpload(BulkUploadViewModel model, CancellationToken cancellationToken)
    {
        if (!storage.IsCloudinaryConfigured || !await storage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken))
        {
            ModelState.AddModelError(nameof(model.Files), "Admin uploads are paused because Cloudinary is not configured or has been disabled in the admin dashboard.");
        }
        if (model.Files.Count == 0)
        {
            ModelState.AddModelError(nameof(model.Files), "Select at least one PDF file.");
        }
        if (model.Files.Count > 25)
        {
            ModelState.AddModelError(nameof(model.Files), "Upload at most 25 files per batch.");
        }
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Bulk Upload";
            await LoadBulkUploadOptionsAsync(model, cancellationToken);
            return View(model);
        }

        var resolvedSubject = await subjectResolver.ResolveAsync(
            model.BranchId, model.SemesterId, model.SubjectName, cancellationToken);
        if (resolvedSubject.Subject is null)
        {
            ModelState.AddModelError(nameof(model.SubjectName), resolvedSubject.Error!);
            ViewData["Title"] = "Bulk Upload";
            await LoadBulkUploadOptionsAsync(model, cancellationToken);
            return View(model);
        }

        var batch = new UploadBatch
        {
            Id = Guid.NewGuid(),
            Name = $"Bulk upload {DateTime.UtcNow:yyyy-MM-dd HH:mm}",
            UploadedByUserId = userManagerId(),
            TotalItems = model.Files.Count,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.UploadBatches.Add(batch);

        foreach (var file in model.Files)
        {
            var item = new UploadBatchItem
            {
                Id = Guid.NewGuid(),
                BatchId = batch.Id,
                FileName = Path.GetFileName(file.FileName),
                Status = UploadBatchItemStatus.Processing,
                CreatedAtUtc = DateTime.UtcNow
            };
            db.UploadBatchItems.Add(item);
            if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                item.Status = UploadBatchItemStatus.Failed;
                item.ErrorMessage = "Only individual PDF files are supported in bulk uploads.";
                batch.FailedItems++;
            }
            else
            {
                var validation = await storage.ValidateAndStoreAsync(
                    file,
                    false,
                    cancellationToken,
                    FileStorageTarget.AdminCloudinary);
                if (!validation.IsValid)
                {
                    item.Status = validation.Error?.Contains("SHA-256", StringComparison.OrdinalIgnoreCase) == true
                        ? UploadBatchItemStatus.Duplicate
                        : UploadBatchItemStatus.Failed;
                    item.ErrorMessage = validation.Error;
                    batch.FailedItems++;
                }
                else
                {
                    item.Status = UploadBatchItemStatus.Succeeded;
                    var now = DateTime.UtcNow;
                    var title = Path.GetFileNameWithoutExtension(file.FileName).Replace('_', ' ').Trim();
                    var note = new Note
                    {
                        Id = Guid.NewGuid(),
                        Title = string.IsNullOrWhiteSpace(title) ? "Untitled note" : title,
                        BranchId = model.BranchId,
                        SemesterId = model.SemesterId,
                        SubjectId = resolvedSubject.Subject.Id,
                        DownloadPrice = model.DownloadPrice,
                        IsPublished = false,
                        IsVerified = false,
                        IsDownloadable = true,
                        PrivatePdfPath = validation.StoredPath,
                        Sha256 = validation.Sha256,
                        PdfSizeBytes = file.Length,
                        CreatedAtUtc = now,
                        UpdatedAtUtc = now
                    };
                    note.Attachments.Add(new NoteAttachment
                    {
                        Id = Guid.NewGuid(),
                        OriginalFileName = Path.GetFileName(file.FileName),
                        ContentType = "application/pdf",
                        StoredPath = validation.StoredPath!,
                        Sha256 = validation.Sha256!,
                        SizeBytes = file.Length,
                        UploadedByUserId = userManagerId(),
                        IsPrimaryPdf = true
                    });
                    db.Notes.Add(note);
                    item.NoteId = note.Id;
                    batch.CompletedItems++;
                }
            }
            item.CompletedAtUtc = DateTime.UtcNow;
        }
        if (batch.CompletedItems == 0 && resolvedSubject.IsNew)
        {
            db.Subjects.Remove(resolvedSubject.Subject);
        }
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = $"{batch.CompletedItems} file(s) added to the verification queue; {batch.FailedItems} file(s) failed.";
        return View("BulkResult", batch);
    }

    private string userManagerId()
    {
        return User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "unknown";
    }

    private void AddValidationErrors(IEnumerable<ValidationResult> validationResults)
    {
        foreach (var result in validationResults)
        {
            var members = result.MemberNames.DefaultIfEmpty("");
            foreach (var member in members)
            {
                if (!ModelState.TryGetValue(member, out var entry) || entry.Errors.Count == 0)
                {
                    ModelState.AddModelError(member, result.ErrorMessage ?? "The submitted value is invalid.");
                }
            }
        }
    }

    private async Task LoadUploadOptionsAsync(CancellationToken cancellationToken, bool isPyqUpload = false)
    {
        ViewBag.IsPyqUpload = isPyqUpload;
        ViewData["Title"] = isPyqUpload ? "Upload PYQ" : "Upload notes";
        ViewBag.CloudinaryConfigured = storage.IsCloudinaryConfigured;
        ViewBag.CloudinaryUploadEnabled = await storage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken);
        ViewBag.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
        ViewBag.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
    }

    private async Task<BulkUploadViewModel> LoadBulkUploadOptionsAsync(BulkUploadViewModel model, CancellationToken cancellationToken)
    {
        ViewBag.CloudinaryConfigured = storage.IsCloudinaryConfigured;
        ViewBag.CloudinaryUploadEnabled = await storage.IsAdminCloudinaryUploadEnabledAsync(cancellationToken);
        model.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
        model.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
        return model;
    }
}

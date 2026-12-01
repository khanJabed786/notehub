using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.ViewModels;

namespace NoteHub.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin")]
public sealed class UploadController(
    NoteHubDbContext db,
    IPdfStorageService storage,
    IAuditLogService auditLogs,
    SubjectResolutionService subjectResolver) : Controller
{
    [HttpGet("Upload")]
    public async Task<IActionResult> Upload(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Single Upload";
        ViewBag.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
        ViewBag.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
        return View(new AdminUploadViewModel());
    }

    [HttpPost("Upload")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(30 * 1024 * 1024)]
    public async Task<IActionResult> Upload(AdminUploadViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || model.Pdf is null)
        {
            ViewData["Title"] = "Single Upload";
            ViewBag.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive).ToListAsync(cancellationToken);
            ViewBag.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
                .Where(x => x.IsActive && x.Branch.IsActive).ToListAsync(cancellationToken);
            return View(model);
        }

        var resolvedSubject = await subjectResolver.ResolveAsync(
            model.BranchId, model.SemesterId, model.SubjectName, cancellationToken);
        if (resolvedSubject.Subject is null)
        {
            ModelState.AddModelError(nameof(model.SubjectName), resolvedSubject.Error!);
            await LoadUploadOptionsAsync(cancellationToken);
            return View(model);
        }

        var validation = await storage.ValidateAndStoreAsync(model.Pdf, false, cancellationToken);
        if (!validation.IsValid)
        {
            if (resolvedSubject.IsNew)
            {
                db.Subjects.Remove(resolvedSubject.Subject);
            }
            ModelState.AddModelError("Pdf", validation.Error ?? "PDF validation failed.");
            ViewData["Title"] = "Single Upload";
            await LoadUploadOptionsAsync(cancellationToken);
            return View(model);
        }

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
            IsPublished = false,
            IsVerified = false,
            IsDownloadable = model.IsDownloadable,
            PrivatePdfPath = validation.StoredPath,
            Sha256 = validation.Sha256,
            PdfSizeBytes = model.Pdf.Length,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.Notes.Add(note);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogs.WriteAsync("NoteUploaded", User.Identity?.Name, "Note", note.Id.ToString(), note.Title,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        TempData["StatusMessage"] = "PDF uploaded to the verification queue. It is not public until an administrator reviews it.";
        return Redirect("/Admin/Notes?state=pending");
    }

    [HttpGet("Submissions")]
    public async Task<IActionResult> Submissions(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Public Submissions";
        var items = await db.AnonymousSubmissions.AsNoTracking()
            .Include(x => x.Branch).Include(x => x.Semester).Include(x => x.Subject)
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
        var pdfPath = storage.ResolveAbsolutePath(submission.QuarantinePdfPath);
        if (!System.IO.File.Exists(pdfPath))
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Content-Disposition"] = "inline";
        return File(System.IO.File.OpenRead(pdfPath), "application/pdf");
    }

    [HttpPost("Submissions/{id}/Approve")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveSubmission(Guid id, CancellationToken cancellationToken)
    {
        var submission = await db.AnonymousSubmissions.FindAsync([id], cancellationToken);
        if (submission is null || submission.Status != SubmissionStatus.Pending)
        {
            return NotFound();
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
            PrivatePdfPath = storage.ResolveAbsolutePath(submission.QuarantinePdfPath),
            Sha256 = submission.Sha256,
            PdfSizeBytes = submission.PdfSizeBytes,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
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
        return View(await LoadBulkUploadOptionsAsync(new BulkUploadViewModel(), cancellationToken));
    }

    [HttpPost("BulkUpload")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(110 * 1024 * 1024)]
    public async Task<IActionResult> BulkUpload(BulkUploadViewModel model, CancellationToken cancellationToken)
    {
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
                var validation = await storage.ValidateAndStoreAsync(file, false, cancellationToken);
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

    private async Task LoadUploadOptionsAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Single Upload";
        ViewBag.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
        ViewBag.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
    }

    private async Task<BulkUploadViewModel> LoadBulkUploadOptionsAsync(BulkUploadViewModel model, CancellationToken cancellationToken)
    {
        model.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
        model.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
        return model;
    }
}

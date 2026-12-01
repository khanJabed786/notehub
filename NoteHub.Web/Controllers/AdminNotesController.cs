using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.ViewModels;
using System.Text.RegularExpressions;

namespace NoteHub.Web.Controllers;

[Authorize(Roles = "Admin")]
[Route("Admin/Notes")]
public sealed class AdminNotesController(
    NoteHubDbContext db,
    IAuditLogService auditLogs,
    IPdfStorageService pdfStorage,
    SubjectResolutionService subjectResolver,
    IWebHostEnvironment environment) : Controller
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
        var pdfPath = pdfStorage.ResolveAbsolutePath(note.PrivatePdfPath);
        if (!System.IO.File.Exists(pdfPath))
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Content-Disposition"] = "inline";
        return File(System.IO.File.OpenRead(pdfPath), "application/pdf");
    }

    [HttpPost("{id:guid}/Verify")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(Guid id, bool publish, CancellationToken cancellationToken)
    {
        var note = await db.Notes.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }
        if (string.IsNullOrWhiteSpace(note.PrivatePdfPath) ||
            !System.IO.File.Exists(pdfStorage.ResolveAbsolutePath(note.PrivatePdfPath)))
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
        var note = await db.Notes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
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
            IsDownloadable = note.IsDownloadable,
            IsVerified = note.IsVerified,
            IsPublished = note.IsPublished,
            UpiId = note.UpiId,
            CurrentUpiQrImagePath = note.UpiQrImagePath
        };
        await LoadEditOptionsAsync(model, cancellationToken);
        ViewData["Title"] = "Edit note";
        ViewBag.NoteId = note.Id;
        return View(model);
    }

    [HttpPost("{id:guid}/Edit")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(30 * 1024 * 1024)]
    public async Task<IActionResult> Edit(Guid id, AdminNoteEditViewModel model, CancellationToken cancellationToken)
    {
        var note = await db.Notes.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }

        if (model.IsPublished && !model.IsVerified)
        {
            ModelState.AddModelError(nameof(model.IsVerified), "A note must be verified before it can be published.");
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
                if (model.Pdf is not null)
                {
                    var validation = await pdfStorage.ValidateAndStoreAsync(model.Pdf, false, cancellationToken);
                    if (!validation.IsValid)
                    {
                        ModelState.AddModelError(nameof(model.Pdf), validation.Error ?? "PDF validation failed.");
                    }
                    else
                    {
                        note.PrivatePdfPath = validation.StoredPath;
                        note.Sha256 = validation.Sha256;
                        note.PdfSizeBytes = model.Pdf.Length;
                    }
                }

                if (ModelState.IsValid)
                {
                    note.Title = model.Title.Trim();
                    note.Description = model.Description?.Trim();
                    note.BranchId = model.BranchId;
                    note.SemesterId = model.SemesterId;
                    note.SubjectId = resolvedSubject.Subject.Id;
                    note.DownloadPrice = model.DownloadPrice;
                    note.IsDownloadable = model.IsDownloadable;
                    note.IsVerified = model.IsVerified;
                    note.IsPublished = model.IsPublished;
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
                    await db.SaveChangesAsync(cancellationToken);

                    if ((model.RemoveUpiQrImage || newQrPath is not null) && previousQrPath is not null)
                    {
                        DeletePaymentQr(previousQrPath);
                    }
                    if (model.Pdf is not null && previousPdfPath is not null && previousPdfHash != note.Sha256)
                    {
                        var oldPdf = pdfStorage.ResolveAbsolutePath(previousPdfPath);
                        if (System.IO.File.Exists(oldPdf))
                        {
                            System.IO.File.Delete(oldPdf);
                        }
                    }
                    await auditLogs.WriteAsync("NoteUpdated", User.Identity?.Name, "Note", note.Id.ToString(), note.Title,
                        HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
                    TempData["StatusMessage"] = "Note updated.";
                    return RedirectToAction(nameof(Index));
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
        return View(model);
    }

    [HttpPost("{id:guid}/Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Notes.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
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

        var storedPdf = note.PrivatePdfPath;
        db.Notes.Remove(note);
        await db.SaveChangesAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(storedPdf))
        {
            var pdfPath = pdfStorage.ResolveAbsolutePath(storedPdf);
            if (System.IO.File.Exists(pdfPath))
            {
                System.IO.File.Delete(pdfPath);
            }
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

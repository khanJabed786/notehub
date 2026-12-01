using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.ViewModels;
using Npgsql;

namespace NoteHub.Web.Controllers;

[Route("Submit")]
public sealed class SubmissionController(
    NoteHubDbContext db,
    IPdfStorageService storage,
    SubjectResolutionService subjectResolver) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Submit Engineering Notes";
        try
        {
            ViewBag.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
            ViewBag.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
                .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            ViewBag.Branches = Array.Empty<Branch>();
            ViewBag.Semesters = Array.Empty<Semester>();
        }
        return View(new SubmissionViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("admin-login")]
    [RequestSizeLimit(30 * 1024 * 1024)]
    public async Task<IActionResult> Index(SubmissionViewModel model, CancellationToken cancellationToken)
    {
        if (!model.CopyrightConfirmed || !model.TermsAccepted)
        {
            ModelState.AddModelError("", "You must confirm copyright ownership and accept the terms.");
        }
        if (model.Pdf is null)
        {
            ModelState.AddModelError("Pdf", "A PDF file is required.");
        }
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Submit Engineering Notes";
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
            await LoadSubmissionOptionsAsync(cancellationToken);
            return View(model);
        }

        var validation = await storage.ValidateAndStoreAsync(model.Pdf!, true, cancellationToken);
        if (!validation.IsValid)
        {
            if (resolvedSubject.IsNew)
            {
                db.Subjects.Remove(resolvedSubject.Subject);
            }
            ModelState.AddModelError("Pdf", validation.Error ?? "PDF validation failed.");
            await LoadSubmissionOptionsAsync(cancellationToken);
            return View(model);
        }

        var statusToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var tokenHash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(statusToken))).ToLowerInvariant();
        var submission = new AnonymousSubmission
        {
            Id = Guid.NewGuid(),
            ReferenceNumber = $"NH-{DateTime.UtcNow:yyyy}-{RandomNumberGenerator.GetInt32(10000000, 100000000)}",
            StatusLookupTokenHash = tokenHash,
            ContributorName = model.ContributorName?.Trim(),
            Email = model.Email?.Trim(),
            Title = model.Title.Trim(),
            BranchId = model.BranchId,
            SemesterId = model.SemesterId,
            SubjectId = resolvedSubject.Subject.Id,
            Description = model.Description?.Trim(),
            QuarantinePdfPath = validation.StoredPath!,
            OriginalFileName = model.Pdf!.FileName,
            Sha256 = validation.Sha256!,
            PdfSizeBytes = model.Pdf.Length,
            Status = SubmissionStatus.Pending,
            CopyrightConfirmed = model.CopyrightConfirmed,
            TermsAccepted = model.TermsAccepted,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.AnonymousSubmissions.Add(submission);
        await db.SaveChangesAsync(cancellationToken);

        ViewBag.ReferenceNumber = submission.ReferenceNumber;
        ViewBag.StatusToken = statusToken;
        ViewData["Title"] = "Submission Received";
        return View("Received");
    }

    [HttpGet("Status")]
    public IActionResult Status()
    {
        ViewData["Title"] = "Check Submission Status";
        return View();
    }

    [HttpPost("Status")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("admin-login")]
    public async Task<IActionResult> Status(string? reference, string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(token))
        {
            ModelState.AddModelError("", "Reference number and status token are required.");
            return View();
        }
        var tokenHash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        var submission = await db.AnonymousSubmissions.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ReferenceNumber == reference.Trim() && x.StatusLookupTokenHash == tokenHash, cancellationToken);
        if (submission is null)
        {
            ModelState.AddModelError("", "No matching submission was found.");
            return View();
        }
        ViewBag.Status = submission.Status.ToString();
        ViewBag.RejectionReason = submission.RejectionReason;
        ViewData["Title"] = "Submission Status";
        return View("StatusResult");
    }

    private async Task LoadSubmissionOptionsAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Submit Engineering Notes";
        ViewBag.Branches = await db.Branches.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.DisplayOrder).ToListAsync(cancellationToken);
        ViewBag.Semesters = await db.Semesters.AsNoTracking().Include(x => x.Branch)
            .Where(x => x.IsActive && x.Branch.IsActive).OrderBy(x => x.Number).ToListAsync(cancellationToken);
    }
}

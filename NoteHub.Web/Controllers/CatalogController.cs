using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Interfaces;
using NoteHub.Infrastructure.Data;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Services;
using NoteHub.Web.ViewModels;
using System.Security.Cryptography;
using System.Text;

namespace NoteHub.Web.Controllers;

public sealed class CatalogController(
    INoteCatalogService catalog,
    NoteHubDbContext db,
    IPdfStorageService storage) : Controller
{
    [HttpGet("/notes")]
    public async Task<IActionResult> Explore(
        string? q,
        string? branch,
        int? semester,
        string? subject,
        string? sort,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        var model = new NoteSearchViewModel
        {
            Query = q,
            BranchSlug = branch,
            Semester = semester,
            SubjectSlug = subject,
            Sort = sort ?? "latest",
            Branches = await catalog.GetBranchesAsync(cancellationToken),
            Subjects = await catalog.GetSubjectsAsync(branch, semester, cancellationToken),
            Notes = await catalog.SearchNotesAsync(q, branch, semester, subject, sort, page, 12, cancellationToken)
        };

        ViewData["Title"] = "Explore Engineering Notes";
        return View(model);
    }

    [HttpGet("/pyq")]
    public async Task<IActionResult> PreviousYearQuestions(
        string? q,
        int? year,
        CancellationToken cancellationToken)
    {
        var query = db.Notes.AsNoTracking()
            .Include(x => x.Branch)
            .Include(x => x.Semester)
            .Include(x => x.Subject)
            .Include(x => x.Attachments)
            .Where(x => x.IsPreviousYearQuestion && x.IsPublished && x.Branch.IsActive &&
                x.Semester.IsActive && x.Subject.IsActive);
        if (year.HasValue)
        {
            query = query.Where(x => x.ExamYear == year.Value);
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            if (term.Length > 100)
            {
                term = term[..100];
            }
            query = query.Where(x =>
                EF.Functions.ILike(x.Title, $"%{term}%") ||
                EF.Functions.ILike(x.ExamName!, $"%{term}%") ||
                EF.Functions.ILike(x.Subject.Name, $"%{term}%"));
        }

        ViewBag.Query = q;
        ViewBag.Year = year;
        ViewBag.Years = await db.Notes.AsNoTracking()
            .Where(x => x.IsPreviousYearQuestion && x.IsPublished && x.ExamYear.HasValue)
            .Select(x => x.ExamYear!.Value)
            .Distinct()
            .OrderByDescending(x => x)
            .ToListAsync(cancellationToken);
        ViewData["Title"] = "Previous Year Questions";
        return View(await query
            .OrderByDescending(x => x.ExamYear)
            .ThenBy(x => x.ExamName)
            .ThenByDescending(x => x.CreatedAtUtc)
            .Take(60)
            .ToListAsync(cancellationToken));
    }

    [HttpGet("/branches")]
    public async Task<IActionResult> Branches(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Engineering Branches";
        return View(await catalog.GetBranchesAsync(cancellationToken));
    }

    [HttpGet("/branches/{slug}")]
    public async Task<IActionResult> Branch(string slug, CancellationToken cancellationToken)
    {
        var branch = await catalog.GetBranchAsync(slug, cancellationToken);
        if (branch is null)
        {
            return NotFound();
        }

        ViewData["Title"] = branch.Name;
        ViewBag.Branch = branch;
        ViewBag.Semesters = await catalog.GetSemestersAsync(slug, cancellationToken);
        ViewBag.Subjects = await catalog.GetSubjectsAsync(slug, null, cancellationToken);
        ViewBag.Notes = await catalog.SearchNotesAsync(null, slug, null, null, "latest", 1, 12, cancellationToken);
        return View();
    }

    [HttpGet("/semesters")]
    public async Task<IActionResult> Semesters(string? branch, CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Semesters";
        ViewBag.Branches = await catalog.GetBranchesAsync(cancellationToken);
        return View(await catalog.GetSemestersAsync(branch, cancellationToken));
    }

    [HttpGet("/subjects")]
    public async Task<IActionResult> Subjects(string? branch, int? semester, CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Subjects";
        ViewBag.Branches = await catalog.GetBranchesAsync(cancellationToken);
        return View(await catalog.GetSubjectsAsync(branch, semester, cancellationToken));
    }

    [HttpGet("/subjects/{slug}")]
    public async Task<IActionResult> Subject(string slug, CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Subject";
        var subjects = await catalog.GetSubjectsAsync(null, null, cancellationToken);
        var subject = subjects.FirstOrDefault(x => x.Slug == slug);
        if (subject is null)
        {
            return NotFound();
        }

        ViewData["Title"] = subject.Name;
        ViewBag.Subject = subject;
        ViewBag.Notes = await catalog.SearchNotesAsync(null, subject.BranchSlug, subject.SemesterNumber, slug, "latest", 1, 12, cancellationToken);
        return View();
    }

    [HttpGet("/notes/{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var note = await catalog.GetPublishedNoteAsync(id, cancellationToken);
        if (note is null)
        {
            return NotFound();
        }

        var entity = await db.Notes.FirstOrDefaultAsync(x => x.Id == id && x.IsPublished, cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        entity.ViewCount++;
        await db.SaveChangesAsync(cancellationToken);

        var cookieName = "NH_ANON_SESSION";
        if (!Request.Cookies.TryGetValue(cookieName, out var anonymousId) || string.IsNullOrWhiteSpace(anonymousId))
        {
            anonymousId = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            Response.Cookies.Append(cookieName, anonymousId, new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                Secure = Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddDays(30)
            });
        }

        var sessionHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(anonymousId))).ToLowerInvariant();
        db.ReadingSessions.Add(new ReadingSession
        {
            Id = Guid.NewGuid(),
            NoteId = id,
            AnonymousSessionIdHash = sessionHash,
            Route = $"/notes/{id}",
            StartedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);

        ViewData["Title"] = note.Title;
        ViewBag.SolutionVideoEmbedUrl =
            entity.IsPreviousYearQuestion &&
            YouTubeVideoUrlValidation.TryGetVideoId(note.SolutionVideoUrl ?? "", out var videoId)
                ? $"https://www.youtube-nocookie.com/embed/{videoId}"
                : null;
        ViewBag.Related = await catalog.GetRelatedNotesAsync(id, entity.SubjectId, cancellationToken);
        return View(note);
    }

    [HttpGet("/notes/{id:guid}/files/{attachmentId:guid}")]
    public async Task<IActionResult> OpenAttachment(
        Guid id,
        Guid attachmentId,
        bool download = false,
        CancellationToken cancellationToken = default)
    {
        var note = await db.Notes.AsNoTracking()
            .Where(x => x.Id == id && x.IsPublished)
            .Select(x => new
            {
                x.DownloadPrice,
                x.SolutionPrice,
                x.IsPreviousYearQuestion,
                x.IsDownloadable
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (note is null)
        {
            return NotFound();
        }

        var attachment = await db.NoteAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.NoteId == id && x.Id == attachmentId, cancellationToken);
        if (attachment is null || !await storage.ExistsAsync(attachment.StoredPath, cancellationToken))
        {
            return NotFound();
        }
        if (attachment.IsSolution &&
            (!note.IsPreviousYearQuestion || note.SolutionPrice > 0 || !note.IsDownloadable))
        {
            return Forbid();
        }
        var canPreview = UploadFileFormatValidator.IsInlinePreviewAllowed(attachment.ContentType);
        var isAttachmentDownload = download || !canPreview;
        if (isAttachmentDownload && (!note.IsDownloadable || note.DownloadPrice > 0) &&
            !(attachment.IsSolution && note.SolutionPrice <= 0 && note.IsPreviousYearQuestion))
        {
            return Forbid();
        }

        Response.Headers["Cache-Control"] = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!isAttachmentDownload)
        {
            Response.Headers["Content-Disposition"] = "inline";
            return File(
                await storage.OpenReadAsync(attachment.StoredPath, cancellationToken),
                attachment.ContentType);
        }

        return File(
            await storage.OpenReadAsync(attachment.StoredPath, cancellationToken),
            attachment.ContentType,
            attachment.OriginalFileName);
    }
}

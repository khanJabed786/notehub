using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NoteHub.Infrastructure.Data;
using NoteHub.Infrastructure.Services;

namespace NoteHub.Web.Controllers;

[Route("reader")]
public sealed class ReaderController(
    NoteHubDbContext db,
    IMemoryCache cache,
    IPdfStorageService pdfStorage) : Controller
{
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Read(Guid id, CancellationToken cancellationToken)
    {
        var note = await db.Notes.AsNoTracking()
            .Include(x => x.Branch)
            .Include(x => x.Semester)
            .Include(x => x.Subject)
            .FirstOrDefaultAsync(x =>
                x.Id == id && x.IsPublished && x.Branch.IsActive && x.Semester.IsActive && x.Subject.IsActive,
                cancellationToken);
        if (note is null || string.IsNullOrWhiteSpace(note.PrivatePdfPath) ||
            !System.IO.File.Exists(pdfStorage.ResolveAbsolutePath(note.PrivatePdfPath)))
        {
            return NotFound();
        }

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
                Expires = DateTimeOffset.UtcNow.AddHours(8)
            });
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        cache.Set($"reader:{token}", note.Id, TimeSpan.FromMinutes(10));
        var sessionHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(anonymousId))).ToLowerInvariant();
        var watermarkTime = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'");

        ViewData["Title"] = note.Title;
        ViewBag.NoteId = note.Id;
        ViewBag.Token = token;
        ViewBag.SessionId = sessionHash[..12].ToUpperInvariant();
        ViewBag.WatermarkTime = watermarkTime;
        ViewBag.NoteTitle = note.Title;
        ViewBag.BranchName = note.Branch.Name;
        ViewBag.SubjectName = note.Subject.Name;
        Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        Response.Headers["Pragma"] = "no-cache";
        return View();
    }

    [HttpGet("file/{id:guid}")]
    public async Task<IActionResult> File(Guid id, string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) ||
            !cache.TryGetValue($"reader:{token}", out Guid cachedId) ||
            cachedId != id)
        {
            return NotFound();
        }

        var note = await db.Notes.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.Id == id && x.IsPublished && x.Branch.IsActive && x.Semester.IsActive && x.Subject.IsActive,
                cancellationToken);
        if (note is null || string.IsNullOrWhiteSpace(note.PrivatePdfPath))
        {
            return NotFound();
        }

        var pdfPath = pdfStorage.ResolveAbsolutePath(note.PrivatePdfPath);
        if (!System.IO.File.Exists(pdfPath))
        {
            return NotFound();
        }

        var stream = System.IO.File.Open(pdfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Content-Disposition"] = "inline";
        return File(stream, "application/pdf");
    }
}

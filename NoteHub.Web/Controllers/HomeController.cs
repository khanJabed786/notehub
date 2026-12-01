using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Infrastructure.Data;
using NoteHub.Web.Models;
using Npgsql;

namespace NoteHub.Web.Controllers;

public class HomeController : Controller
{
    private readonly NoteHubDbContext _db;

    public HomeController(NoteHubDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index()
    {
        var branches = new List<NoteHub.Core.Entities.Branch>();
        var notes = new List<NoteHub.Core.Entities.Note>();
        var databaseAvailable = true;
        var publishedNoteCount = 0;
        var subjectCount = 0;
        var visitorCount = 0;
        var downloadCount = 0;

        try
        {
            branches = await _db.Branches
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.DisplayOrder)
                .Take(8)
                .ToListAsync();

            notes = await _db.Notes
                .AsNoTracking()
                .Include(x => x.Branch)
                .Include(x => x.Semester)
                .Include(x => x.Subject)
                .Where(x => x.IsPublished && x.Branch.IsActive && x.Semester.IsActive && x.Subject.IsActive)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Take(6)
                .ToListAsync();

            publishedNoteCount = await _db.Notes
                .CountAsync(x => x.IsPublished && x.Branch.IsActive && x.Semester.IsActive && x.Subject.IsActive);
            subjectCount = await _db.Subjects
                .CountAsync(x => x.IsActive && x.Branch.IsActive && x.Semester.IsActive);
            visitorCount = await _db.VisitorVisits
                .Select(x => x.VisitorIdHash)
                .Distinct()
                .CountAsync();
            downloadCount = await _db.DownloadLogs.CountAsync();
        }
        catch (NpgsqlException)
        {
            databaseAvailable = false;
        }

        ViewBag.Branches = branches;
        ViewBag.Notes = notes;
        ViewBag.DatabaseAvailable = databaseAvailable;
        ViewBag.PublishedNoteCount = publishedNoteCount;
        ViewBag.SubjectCount = subjectCount;
        ViewBag.VisitorCount = visitorCount;
        ViewBag.DownloadCount = downloadCount;
        return View();
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [HttpGet("/about")]
    public IActionResult About() => View();

    [HttpGet("/contact")]
    public IActionResult Contact() => View();

    [HttpGet("/pricing")]
    public IActionResult Pricing() => Redirect("/packages");

    [HttpGet("/faq")]
    public IActionResult FAQ() => View();

    [HttpGet("/terms")]
    public IActionResult Terms() => View();

    [HttpGet("/refund-policy")]
    public IActionResult RefundPolicy() => View();

    [HttpGet("/copyright-policy")]
    public IActionResult CopyrightPolicy() => View();

    [HttpGet("/ads.txt")]
    public async Task<IActionResult> AdsTxt(CancellationToken cancellationToken)
    {
        var setting = await _db.AdSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IsEnabled && x.AdsTxtContent != null, cancellationToken);
        return Content(setting?.AdsTxtContent ?? "", "text/plain");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}

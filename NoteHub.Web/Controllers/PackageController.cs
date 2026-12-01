using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Infrastructure.Data;

namespace NoteHub.Web.Controllers;

[Route("packages")]
public sealed class PackageController(NoteHubDbContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Semester Packages";
        var packages = await db.Packages.AsNoTracking()
            .Include(x => x.Branch)
            .Include(x => x.Semester)
            .Where(x => x.IsActive && x.Branch.IsActive && x.Semester.IsActive &&
                x.PackageNotes.Any(item => item.Note.IsPublished))
            .OrderBy(x => x.Branch.DisplayOrder)
            .ThenBy(x => x.Semester.Number)
            .ToListAsync(cancellationToken);
        return View(packages);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var package = await db.Packages.AsNoTracking()
            .Include(x => x.Branch)
            .Include(x => x.Semester)
            .Include(x => x.PackageNotes.Where(item =>
                item.Note.IsPublished && item.Note.Branch.IsActive &&
                item.Note.Semester.IsActive && item.Note.Subject.IsActive))
            .ThenInclude(x => x.Note)
            .ThenInclude(x => x.Subject)
            .FirstOrDefaultAsync(x =>
                x.Id == id &&
                x.IsActive &&
                x.Branch.IsActive &&
                x.Semester.IsActive &&
                x.PackageNotes.Any(item =>
                    item.Note.IsPublished &&
                    item.Note.Branch.IsActive &&
                    item.Note.Semester.IsActive &&
                    item.Note.Subject.IsActive),
                cancellationToken);
        if (package is null)
        {
            return NotFound();
        }
        ViewData["Title"] = package.Title;
        return View(package);
    }
}

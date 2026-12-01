using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;
using NoteHub.Web.ViewModels;

namespace NoteHub.Web.Controllers;

[Route("feedback")]
public sealed class FeedbackController(NoteHubDbContext db) : Controller
{
    [HttpGet("")]
    public IActionResult Index()
    {
        ViewData["Title"] = "Share feedback";
        return View(new PublicFeedbackViewModel());
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(PublicFeedbackViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Share feedback";
            return View(model);
        }

        db.Feedback.Add(new Feedback
        {
            Id = Guid.NewGuid(),
            Category = model.Category,
            Message = model.Message.Trim(),
            Email = model.Email.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Received));
    }

    [HttpGet("received")]
    public IActionResult Received()
    {
        ViewData["Title"] = "Feedback received";
        return View();
    }

    [HttpGet("/Admin/Feedback")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Admin(int page = 1, CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Feedback";
        const int pageSize = 50;
        page = Math.Max(1, page);
        var feedbackQuery = db.Feedback.AsNoTracking()
            .OrderBy(x => x.Status == "New" ? 0 : 1)
            .ThenByDescending(x => x.CreatedAtUtc);
        var total = await feedbackQuery.CountAsync(cancellationToken);
        var feedback = await feedbackQuery.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        ViewBag.Page = page;
        ViewBag.TotalPages = (int)Math.Ceiling(total / (double)pageSize);
        return View("Admin", feedback);
    }

    [HttpPost("/Admin/Feedback/{id:guid}/Status")]
    [Authorize(Roles = "Admin")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(Guid id, string status, CancellationToken cancellationToken)
    {
        if (status is not ("New" or "Reviewed" or "Closed"))
        {
            return BadRequest();
        }

        var item = await db.Feedback.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (item is null)
        {
            return NotFound();
        }
        item.Status = status;
        await db.SaveChangesAsync(cancellationToken);
        TempData["StatusMessage"] = "Feedback status updated.";
        return RedirectToAction(nameof(Admin));
    }
}

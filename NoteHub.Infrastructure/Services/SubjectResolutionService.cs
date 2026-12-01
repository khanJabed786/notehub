using Microsoft.EntityFrameworkCore;
using NoteHub.Core.Entities;
using NoteHub.Infrastructure.Data;

namespace NoteHub.Infrastructure.Services;

public sealed class SubjectResolutionService(NoteHubDbContext db)
{
    public async Task<(Subject? Subject, string? Error, bool IsNew)> ResolveAsync(
        Guid branchId,
        Guid semesterId,
        string subjectName,
        CancellationToken cancellationToken)
    {
        var name = subjectName.Trim();
        if (name.Length is 0 or > 150)
        {
            return (null, "Enter a subject name up to 150 characters.", false);
        }

        var semesterIsActive = await db.Semesters.AsNoTracking().AnyAsync(
            x => x.Id == semesterId && x.BranchId == branchId && x.IsActive && x.Branch.IsActive,
            cancellationToken);
        if (!semesterIsActive)
        {
            return (null, "Select an active semester belonging to the selected branch.", false);
        }

        var slug = SubjectSlugGenerator.Create(name);
        if (slug.Length is 0 or > 150)
        {
            return (null, "Enter a subject name containing letters or numbers.", false);
        }

        var subject = await db.Subjects.SingleOrDefaultAsync(
            x => x.BranchId == branchId && x.SemesterId == semesterId && x.Slug == slug,
            cancellationToken);
        if (subject is not null)
        {
            return subject.IsActive
                ? (subject, null, false)
                : (null, "This subject is inactive. Ask an administrator to reactivate it.", false);
        }

        subject = new Subject
        {
            Id = Guid.NewGuid(),
            BranchId = branchId,
            SemesterId = semesterId,
            Name = name,
            Slug = slug,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        db.Subjects.Add(subject);
        return (subject, null, true);
    }
}

public static class SubjectSlugGenerator
{
    public static string Create(string value)
    {
        var slug = new System.Text.StringBuilder(value.Length);
        var previousWasSeparator = true;
        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                slug.Append(character);
                previousWasSeparator = false;
            }
            else if (!previousWasSeparator)
            {
                slug.Append('-');
                previousWasSeparator = true;
            }
        }
        return slug.ToString().Trim('-');
    }
}

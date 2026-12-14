using Microsoft.EntityFrameworkCore;
using NoteHub.Core.DTOs;
using NoteHub.Core.Interfaces;
using NoteHub.Infrastructure.Data;
using Npgsql;

namespace NoteHub.Infrastructure.Services;

public sealed class NoteCatalogService(NoteHubDbContext db) : INoteCatalogService
{
    public async Task<IReadOnlyList<BranchListItemDto>> GetBranchesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Branches.AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.DisplayOrder)
                .Select(x => new BranchListItemDto(
                    x.Id, x.Name, x.Slug, x.ShortDescription, x.DisplayOrder,
                    x.Semesters.Count(s => s.IsActive),
                    db.Notes.Count(n => n.IsPublished && n.BranchId == x.Id)))
                .ToListAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            return Array.Empty<BranchListItemDto>();
        }
    }

    public async Task<IReadOnlyList<SemesterListItemDto>> GetSemestersAsync(string? branchSlug, CancellationToken cancellationToken = default)
    {
        try
        {
            var query = db.Semesters.AsNoTracking().Where(x => x.IsActive && x.Branch.IsActive);
            if (!string.IsNullOrWhiteSpace(branchSlug))
            {
                query = query.Where(x => x.Branch.Slug == branchSlug);
            }

            return await query
                .OrderBy(x => x.Branch.DisplayOrder)
                .ThenBy(x => x.Number)
                .Select(x => new SemesterListItemDto(
                    x.Id, x.Number, x.Name, x.Branch.Name, x.Branch.Slug,
                    x.Subjects.Count(s => s.IsActive),
                    db.Notes.Count(n => n.IsPublished && n.SemesterId == x.Id)))
                .ToListAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            return Array.Empty<SemesterListItemDto>();
        }
    }

    public async Task<IReadOnlyList<SubjectListItemDto>> GetSubjectsAsync(string? branchSlug, int? semester, CancellationToken cancellationToken = default)
    {
        try
        {
            var query = db.Subjects.AsNoTracking()
                .Where(x => x.IsActive && x.Branch.IsActive && x.Semester.IsActive);
            if (!string.IsNullOrWhiteSpace(branchSlug))
            {
                query = query.Where(x => x.Branch.Slug == branchSlug);
            }
            if (semester.HasValue)
            {
                query = query.Where(x => x.Semester.Number == semester.Value);
            }

            return await query
                .OrderBy(x => x.Branch.DisplayOrder)
                .ThenBy(x => x.Semester.Number)
                .ThenBy(x => x.Name)
                .Select(x => new SubjectListItemDto(
                    x.Id, x.Name, x.Slug, x.Branch.Name, x.Branch.Slug,
                    x.Semester.Number,
                    db.Notes.Count(n => n.IsPublished && n.SubjectId == x.Id)))
                .ToListAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            return Array.Empty<SubjectListItemDto>();
        }
    }

    public async Task<PagedResult<NoteSearchItemDto>> SearchNotesAsync(
        string? query,
        string? branchSlug,
        int? semester,
        string? subjectSlug,
        string? sort,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 6, 48);

        try
        {
            var notes = db.Notes.AsNoTracking()
                .Include(x => x.Branch)
                .Include(x => x.Semester)
                .Include(x => x.Subject)
                .Where(x => x.IsPublished && x.Branch.IsActive && x.Semester.IsActive && x.Subject.IsActive);

            if (!string.IsNullOrWhiteSpace(query))
            {
                var term = query.Trim();
                notes = notes.Where(x =>
                    EF.Functions.ILike(x.Title, $"%{term}%") ||
                    (x.Description != null && EF.Functions.ILike(x.Description, $"%{term}%")) ||
                    EF.Functions.ILike(x.Subject.Name, $"%{term}%") ||
                    EF.Functions.ILike(x.Branch.Name, $"%{term}%"));
            }
            if (!string.IsNullOrWhiteSpace(branchSlug))
            {
                notes = notes.Where(x => x.Branch.Slug == branchSlug);
            }
            if (semester.HasValue)
            {
                notes = notes.Where(x => x.Semester.Number == semester.Value);
            }
            if (!string.IsNullOrWhiteSpace(subjectSlug))
            {
                notes = notes.Where(x => x.Subject.Slug == subjectSlug);
            }

            var total = await notes.CountAsync(cancellationToken);
            var ordered = sort switch
            {
                "popular" => notes.OrderByDescending(x => x.ViewCount).ThenByDescending(x => x.CreatedAtUtc),
                "purchased" => notes.OrderByDescending(x => x.PurchaseCount).ThenByDescending(x => x.CreatedAtUtc),
                _ => notes.OrderByDescending(x => x.CreatedAtUtc)
            };

            var items = await ordered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(x => new NoteSearchItemDto(
                    x.Id, x.Title, x.Description, x.Branch.Name, x.Branch.Slug,
                    x.Semester.Number, x.Subject.Name, x.Subject.Slug,
                    x.DownloadPrice, x.ViewCount, x.PurchaseCount, x.CreatedAtUtc))
                .ToListAsync(cancellationToken);

            return new PagedResult<NoteSearchItemDto>(items, page, pageSize, total);
        }
        catch (NpgsqlException)
        {
            return new PagedResult<NoteSearchItemDto>(Array.Empty<NoteSearchItemDto>(), page, pageSize, 0);
        }
    }

    public async Task<BranchListItemDto?> GetBranchAsync(string slug, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Branches.AsNoTracking()
                .Where(x => x.IsActive && x.Slug == slug)
                .Select(x => new BranchListItemDto(
                    x.Id, x.Name, x.Slug, x.ShortDescription, x.DisplayOrder,
                    x.Semesters.Count(s => s.IsActive),
                    db.Notes.Count(n => n.IsPublished && n.BranchId == x.Id)))
                .FirstOrDefaultAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            return null;
        }
    }

    public async Task<NoteDetailDto?> GetPublishedNoteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Notes.AsNoTracking()
                .Where(x => x.Id == id && x.IsPublished)
                .Where(x => x.Branch.IsActive && x.Semester.IsActive && x.Subject.IsActive)
                .Include(x => x.Branch)
                .Include(x => x.Semester)
                .Include(x => x.Subject)
                .Select(x => new NoteDetailDto(
                    x.Id, x.Title, x.Description, x.Branch.Name, x.Branch.Slug,
                    x.Semester.Number, x.Subject.Name, x.Subject.Slug,
                    x.DownloadPrice, x.SolutionPrice, x.IsDownloadable, x.ViewCount, x.PurchaseCount,
                    x.CreatedAtUtc,
                    x.PrivatePdfPath != null,
                    x.IsPreviousYearQuestion,
                    x.ExamName,
                    x.ExamYear,
                    x.SolutionVideoUrl,
                    x.Attachments.OrderBy(file => file.SortOrder)
                        .Select(file => new NoteAttachmentDto(
                            file.Id, file.OriginalFileName, file.ContentType, file.SortOrder, file.IsPrimaryPdf,
                            file.IsSolution))
                        .ToList()))
                .FirstOrDefaultAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<NoteSearchItemDto>> GetRelatedNotesAsync(
        Guid id,
        Guid subjectId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Notes.AsNoTracking()
                .Include(x => x.Branch)
                .Include(x => x.Semester)
                .Include(x => x.Subject)
                .Where(x => x.IsPublished && x.Branch.IsActive && x.Semester.IsActive &&
                    x.Subject.IsActive && x.SubjectId == subjectId && x.Id != id)
                .OrderByDescending(x => x.ViewCount)
                .ThenByDescending(x => x.CreatedAtUtc)
                .Take(4)
                .Select(x => new NoteSearchItemDto(
                    x.Id, x.Title, x.Description, x.Branch.Name, x.Branch.Slug,
                    x.Semester.Number, x.Subject.Name, x.Subject.Slug,
                    x.DownloadPrice, x.ViewCount, x.PurchaseCount, x.CreatedAtUtc))
                .ToListAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            return Array.Empty<NoteSearchItemDto>();
        }
    }
}

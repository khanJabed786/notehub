using NoteHub.Core.DTOs;

namespace NoteHub.Core.Interfaces;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public interface INoteCatalogService
{
    Task<IReadOnlyList<BranchListItemDto>> GetBranchesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SemesterListItemDto>> GetSemestersAsync(string? branchSlug, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SubjectListItemDto>> GetSubjectsAsync(string? branchSlug, int? semester, CancellationToken cancellationToken = default);
    Task<PagedResult<NoteSearchItemDto>> SearchNotesAsync(
        string? query,
        string? branchSlug,
        int? semester,
        string? subjectSlug,
        string? sort,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<BranchListItemDto?> GetBranchAsync(string slug, CancellationToken cancellationToken = default);
    Task<NoteDetailDto?> GetPublishedNoteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NoteSearchItemDto>> GetRelatedNotesAsync(Guid id, Guid subjectId, CancellationToken cancellationToken = default);
}

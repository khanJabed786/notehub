using NoteHub.Core.DTOs;
using NoteHub.Core.Interfaces;

namespace NoteHub.Web.ViewModels;

public sealed class NoteSearchViewModel
{
    public string? Query { get; init; }
    public string? BranchSlug { get; init; }
    public int? Semester { get; init; }
    public string? SubjectSlug { get; init; }
    public string Sort { get; init; } = "latest";
    public IReadOnlyList<BranchListItemDto> Branches { get; init; } = Array.Empty<BranchListItemDto>();
    public IReadOnlyList<SubjectListItemDto> Subjects { get; init; } = Array.Empty<SubjectListItemDto>();
    public PagedResult<NoteSearchItemDto> Notes { get; init; } =
        new(Array.Empty<NoteSearchItemDto>(), 1, 12, 0);
}

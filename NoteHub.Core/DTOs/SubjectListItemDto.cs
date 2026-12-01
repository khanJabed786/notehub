namespace NoteHub.Core.DTOs;

public sealed record SubjectListItemDto(
    Guid Id,
    string Name,
    string Slug,
    string BranchName,
    string BranchSlug,
    int SemesterNumber,
    int NoteCount);

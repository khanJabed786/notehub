namespace NoteHub.Core.DTOs;

public sealed record SemesterListItemDto(
    Guid Id,
    int Number,
    string Name,
    string BranchName,
    string BranchSlug,
    int SubjectCount,
    int NoteCount);

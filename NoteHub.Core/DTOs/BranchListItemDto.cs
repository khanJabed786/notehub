namespace NoteHub.Core.DTOs;

public sealed record BranchListItemDto(
    Guid Id,
    string Name,
    string Slug,
    string? ShortDescription,
    int DisplayOrder,
    int SemesterCount,
    int NoteCount);

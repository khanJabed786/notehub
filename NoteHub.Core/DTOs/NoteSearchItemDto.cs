namespace NoteHub.Core.DTOs;

public sealed record NoteSearchItemDto(
    Guid Id,
    string Title,
    string? Description,
    string BranchName,
    string BranchSlug,
    int SemesterNumber,
    string SubjectName,
    string SubjectSlug,
    decimal DownloadPrice,
    long ViewCount,
    long PurchaseCount,
    DateTime CreatedAtUtc);

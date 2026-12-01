namespace NoteHub.Core.DTOs;

public sealed record NoteDetailDto(
    Guid Id,
    string Title,
    string? Description,
    string BranchName,
    string BranchSlug,
    int SemesterNumber,
    string SubjectName,
    string SubjectSlug,
    decimal DownloadPrice,
    bool IsDownloadable,
    long ViewCount,
    long PurchaseCount,
    DateTime CreatedAtUtc);

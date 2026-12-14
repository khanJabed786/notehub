namespace NoteHub.Core.Entities;

public sealed class Note
{
    public Guid Id { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public Guid BranchId { get; set; }
    public Guid SemesterId { get; set; }
    public Guid SubjectId { get; set; }
    public decimal DownloadPrice { get; set; }
    public decimal SolutionPrice { get; set; }
    public string? UpiId { get; set; }
    public string? UpiQrImagePath { get; set; }
    public bool IsPublished { get; set; }
    public bool IsVerified { get; set; }
    public bool IsDownloadable { get; set; }
    public bool IsPreviousYearQuestion { get; set; }
    public string? ExamName { get; set; }
    public int? ExamYear { get; set; }
    public string? SolutionVideoUrl { get; set; }
    public long ViewCount { get; set; }
    public long PurchaseCount { get; set; }
    public string? PrivatePdfPath { get; set; }
    public string? CoverImagePath { get; set; }
    public string? Sha256 { get; set; }
    public long PdfSizeBytes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public Branch Branch { get; set; } = null!;
    public Semester Semester { get; set; } = null!;
    public Subject Subject { get; set; } = null!;
    public ICollection<NoteAttachment> Attachments { get; set; } = new List<NoteAttachment>();
}

namespace NoteHub.Core.Entities;

public sealed class NoteAttachment
{
    public Guid Id { get; set; }
    public Guid NoteId { get; set; }
    public required string OriginalFileName { get; set; }
    public required string ContentType { get; set; }
    public required string StoredPath { get; set; }
    public required string Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public string? UploadedByUserId { get; set; }
    public int SortOrder { get; set; }
    public bool IsPrimaryPdf { get; set; }
    public bool IsSolution { get; set; }
    public Note Note { get; set; } = null!;
}
